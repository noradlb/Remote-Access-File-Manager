using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace RemoteFileManager.Agent
{
    /// <summary>
    /// Controls which commands can run remotely and under what constraints.
    /// The policy is loaded from agent.ini and cannot be changed at runtime.
    /// </summary>
    internal sealed class ExecutionPolicy
    {
        public bool Enabled;
        public int MaxTimeoutSeconds;
        public int DefaultTimeoutSeconds;
        public long MaxOutputBytes;
        public bool AllowPowerShell;
        public bool AllowCmd;
        public bool RestrictToSharedFolder;
        public bool UseWhitelist;
        private readonly HashSet<string> _whitelist =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private readonly HashSet<string> _blacklist =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Dangerous commands that are always blocked regardless of whitelist.
        /// These can cause irreversible damage to the system.
        /// </summary>
        private static readonly HashSet<string> HardBlockedCommands =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "format", "diskpart", "bcdedit", "bcdboot",
                "cipher", "sfc", "dism", "reagentc",
                "shutdown", "restart-computer", "stop-computer",
                "clear-disk", "initialize-disk",
                "remove-partition", "clear-recyclebin",
                "set-executionpolicy", "unblock-file",
                "invoke-expression", "iex",
                "start-process", "invoke-command", "invoke-wmimethod",
                "new-service", "set-service", "remove-service",
                "new-scheduledtask", "register-scheduledjob",
                "add-mppreference", "set-mppreference",
                "new-localuser", "add-localgroupmember", "net user", "net localgroup",
                "reg add", "reg delete", "regedit",
                "wmic", "mshta", "cscript", "wscript",
                "certutil", "bitsadmin",
                "powershell", "pwsh", "cmd",
            };

        /// <summary>
        /// Dangerous PowerShell patterns that indicate shell escape attempts.
        /// </summary>
        private static readonly string[] DangerousPatterns = new string[]
        {
            "invoke-expression", "iex ", "iex(", "iex\t",
            "invoke-command",
            "start-process",
            "new-object system.net",
            "new-object net.web",
            "invoke-webrequest", "invoke-restmethod",
            "downloadstring", "downloadfile",
            "system.reflection",
            "add-type",
            "[convert]::",
            "frombase64",
            "encodedcommand",
            "-enc ", "-ec ",
            "bypass", "-nop",
            "hidden", "windowstyle",
            "`", // backtick obfuscation
            "${", // variable obfuscation
            "set-alias",
            "new-alias",
        };

        public static ExecutionPolicy Load(IniFile ini)
        {
            ExecutionPolicy policy = new ExecutionPolicy();
            policy.Enabled = ParseBool(ini.Get("ExecEnabled", "true"));
            policy.AllowPowerShell = ParseBool(ini.Get("ExecAllowPowerShell", "true"));
            policy.AllowCmd = ParseBool(ini.Get("ExecAllowCmd", "true"));
            policy.MaxTimeoutSeconds = ini.GetInt("ExecMaxTimeout", 120, 5, 600);
            policy.DefaultTimeoutSeconds = ini.GetInt("ExecDefaultTimeout", 30, 5, 300);
            policy.MaxOutputBytes = (long)ini.GetInt("ExecMaxOutputKB", 512, 64, 8192) * 1024L;
            policy.RestrictToSharedFolder = ParseBool(ini.Get("ExecRestrictToShared", "true"));
            policy.UseWhitelist = ParseBool(ini.Get("ExecUseWhitelist", "false"));

            string whitelist = ini.Get("ExecWhitelist", string.Empty).Trim();
            if (whitelist.Length > 0)
            {
                string[] items = whitelist.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < items.Length; i++)
                {
                    string item = items[i].Trim();
                    if (item.Length > 0) policy._whitelist.Add(item);
                }
            }

            string blacklist = ini.Get("ExecBlacklist", string.Empty).Trim();
            if (blacklist.Length > 0)
            {
                string[] items = blacklist.Split(new char[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < items.Length; i++)
                {
                    string item = items[i].Trim();
                    if (item.Length > 0) policy._blacklist.Add(item);
                }
            }

            return policy;
        }

        /// <summary>
        /// Validates the requested command against the security policy.
        /// Returns null if allowed, or an error message if blocked.
        /// </summary>
        public string Validate(string command, string shell)
        {
            if (!Enabled) return "تنفيذ الأوامر عن بُعد معطّل على هذا الجهاز.";
            if (string.IsNullOrWhiteSpace(command)) return "الأمر فارغ.";
            if (command.Length > 8192) return "الأمر طويل جداً (الحد الأقصى 8192 حرف).";

            if (shell == "powershell" && !AllowPowerShell)
                return "تنفيذ أوامر PowerShell معطّل على هذا الجهاز.";
            if (shell == "cmd" && !AllowCmd)
                return "تنفيذ أوامر CMD معطّل على هذا الجهاز.";
            if (shell != "powershell" && shell != "cmd")
                return "نوع Shell غير مدعوم. استخدم powershell أو cmd.";

            string lower = command.ToLowerInvariant().Trim();

            // Check hard-blocked commands first
            foreach (string blocked in HardBlockedCommands)
            {
                string blockedLower = blocked.ToLowerInvariant();
                if (lower == blockedLower ||
                    lower.StartsWith(blockedLower + " ", StringComparison.Ordinal) ||
                    lower.StartsWith(blockedLower + "\t", StringComparison.Ordinal) ||
                    lower.Contains(" " + blockedLower + " ") ||
                    lower.Contains("|" + blockedLower) ||
                    lower.Contains("| " + blockedLower) ||
                    lower.Contains(";" + blockedLower) ||
                    lower.Contains("; " + blockedLower) ||
                    lower.Contains("&" + blockedLower) ||
                    lower.Contains("& " + blockedLower))
                {
                    return "الأمر محظور لأسباب أمنية: " + blocked;
                }
            }

            // Check dangerous patterns
            for (int i = 0; i < DangerousPatterns.Length; i++)
            {
                if (lower.Contains(DangerousPatterns[i].ToLowerInvariant()))
                {
                    return "الأمر يحتوي على نمط محظور أمنياً.";
                }
            }

            // Check pipe/redirect chains that could bypass restrictions
            if (ContainsShellEscape(lower))
            {
                return "الأمر يحتوي على أنماط غير مسموح بها (تشغيل shell فرعي أو تحميل كود).";
            }

            // Check user blacklist
            string firstToken = ExtractFirstToken(lower);
            if (_blacklist.Contains(firstToken))
            {
                return "الأمر موجود في القائمة السوداء: " + firstToken;
            }

            // Check whitelist if enabled
            if (UseWhitelist && _whitelist.Count > 0)
            {
                if (!_whitelist.Contains(firstToken))
                {
                    return "الأمر غير موجود في القائمة البيضاء. الأوامر المسموحة: " +
                        string.Join(", ", _whitelist);
                }
            }

            return null; // Allowed
        }

        /// <summary>
        /// Detects attempts to escape the sandbox via nested shells,
        /// encoded commands, or download cradles.
        /// </summary>
        private static bool ContainsShellEscape(string lower)
        {
            // Nested shell invocation
            if (lower.Contains("powershell ") || lower.Contains("powershell.exe") ||
                lower.Contains("pwsh ") || lower.Contains("pwsh.exe") ||
                lower.Contains("cmd /") || lower.Contains("cmd.exe"))
            {
                return true;
            }

            // Base64 encoded commands
            if (lower.Contains("-encodedcommand") || lower.Contains("-enc ") || lower.Contains("-ec "))
            {
                return true;
            }

            return false;
        }

        private static string ExtractFirstToken(string command)
        {
            string trimmed = command.TrimStart();
            int space = trimmed.IndexOfAny(new char[] { ' ', '\t', '|', ';', '&' });
            return space > 0 ? trimmed.Substring(0, space) : trimmed;
        }

        private static bool ParseBool(string value)
        {
            if (string.IsNullOrEmpty(value)) return false;
            return value.Equals("true", StringComparison.OrdinalIgnoreCase) ||
                   value == "1" ||
                   value.Equals("yes", StringComparison.OrdinalIgnoreCase);
        }
    }
}
