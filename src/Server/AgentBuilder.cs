using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Reflection;
using System.Text;

namespace RemoteFileManager.Server
{
    internal sealed class AgentBuildRequest
    {
        public string Host = string.Empty;
        public int Port = ProtocolConstants.DefaultPort;
        public string DisplayName = string.Empty;
        public string SharedFolder = @"%USERPROFILE%\RemoteFileManagerShared";
        public string OutputRoot = string.Empty;
        public bool CreateZip = true;
    }

    internal sealed class AgentBuildResult
    {
        public string OutputDirectory = string.Empty;
        public string ZipPath = string.Empty;
        public string Host = string.Empty;
        public int Port;
        public List<string> Files = new List<string>();
    }

    /// <summary>
    /// Creates a ready-to-deploy agent package: the embedded agent executable, a
    /// preconfigured agent.ini, the two launchers, a short readme and optionally a ZIP.
    /// The token and certificate fingerprint always come from the running server.
    /// </summary>
    internal static class AgentBuilder
    {
        private const string DefaultSharedFolder = @"%USERPROFILE%\RemoteFileManagerShared";
        private const string EmbeddedAgentResource = "RemoteFileManager.Resources.FileManagerAgent.exe";

        public static string GetDefaultOutputRoot()
        {
            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(desktop)) desktop = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            if (string.IsNullOrEmpty(desktop)) desktop = AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(desktop, "RemoteFileManager-Builds");
        }

        public static byte[] LoadEmbeddedAgentExecutable()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(EmbeddedAgentResource))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException("The embedded agent executable is missing from this server build.");
                }
                byte[] data = new byte[stream.Length];
                int offset = 0;
                while (offset < data.Length)
                {
                    int read = stream.Read(data, offset, data.Length - offset);
                    if (read <= 0) break;
                    offset += read;
                }
                return data;
            }
        }

        public static string NormalizeHost(string input)
        {
            string host = (input ?? string.Empty).Trim();
            if (host.Length == 0) throw new InvalidOperationException("أدخل عنوان IP أو اسم مضيف الخادم.");
            if (host.Length > 253) throw new InvalidOperationException("عنوان الخادم طويل جدًا.");
            if (host.IndexOf("://", StringComparison.Ordinal) >= 0)
            {
                throw new InvalidOperationException("اكتب العنوان فقط، دون http:// أو https://.");
            }
            if (host == "." || host == "..") throw new InvalidOperationException("عنوان الخادم غير صالح.");

            if (host.IndexOf(':') >= 0)
            {
                IPAddress address;
                if (!IPAddress.TryParse(host, out address) || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6)
                {
                    throw new InvalidOperationException("العنوان الذي يحتوي على ':' يجب أن يكون عنوان IPv6 صالحًا، مثل 2001:db8::1.");
                }
                return host;
            }

            for (int i = 0; i < host.Length; i++)
            {
                char c = host[i];
                bool allowed = char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_';
                if (!allowed)
                {
                    throw new InvalidOperationException("عنوان الخادم يحتوي على رموز غير مسموحة. استخدم عنوان IP أو اسم مضيف بدون منافذ أو مسارات.");
                }
            }
            if (host[0] == '.' || host[host.Length - 1] == '.')
            {
                throw new InvalidOperationException("عنوان الخادم غير صالح.");
            }
            return host;
        }

        public static int NormalizePort(int port)
        {
            if (port < 1 || port > 65535)
            {
                throw new InvalidOperationException("المنفذ يجب أن يكون رقمًا بين 1 و 65535.");
            }
            return port;
        }

        public static string NormalizeSharedFolder(string input)
        {
            string shared = (input ?? string.Empty).Trim();
            if (shared.Length == 0) shared = DefaultSharedFolder;
            if (shared.Length > 512) throw new InvalidOperationException("مسار المجلد المشترك طويل جدًا.");
            for (int i = 0; i < shared.Length; i++)
            {
                if (char.IsControl(shared[i])) throw new InvalidOperationException("مسار المجلد المشترك يحتوي على أحرف غير صالحة.");
            }
            return shared;
        }

        public static string NormalizeDisplayName(string input)
        {
            string value = (input ?? string.Empty).Trim();
            if (value.Length == 0) return string.Empty;
            StringBuilder sb = new StringBuilder(value.Length);
            for (int i = 0; i < value.Length && sb.Length < 80; i++)
            {
                char c = value[i];
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            return sb.ToString().Trim();
        }

        public static AgentBuildResult Build(AgentBuildRequest request, byte[] agentExecutable, string token, string certificateFingerprint)
        {
            if (request == null) throw new ArgumentNullException("request");
            if (agentExecutable == null || agentExecutable.Length < 1024)
            {
                throw new InvalidOperationException("ملف الوكيل المضمّن غير متوفر في نسخة الخادم هذه.");
            }
            if (string.IsNullOrEmpty(token) || token.Length < 16)
            {
                throw new InvalidOperationException("المفتاح المشترك في إعدادات الخادم غير صالح.");
            }
            string fingerprint = SecurityUtil.NormalizeFingerprint(certificateFingerprint);
            if (!SecurityUtil.IsHex(fingerprint, 64))
            {
                throw new InvalidOperationException("بصمة شهادة الخادم غير صالحة.");
            }

            string host = NormalizeHost(request.Host);
            int port = NormalizePort(request.Port);
            string displayName = NormalizeDisplayName(request.DisplayName);
            string sharedFolder = NormalizeSharedFolder(request.SharedFolder);

            string outputRoot = request.OutputRoot ?? string.Empty;
            outputRoot = outputRoot.Trim();
            if (outputRoot.Length == 0) outputRoot = GetDefaultOutputRoot();
            outputRoot = Path.GetFullPath(Environment.ExpandEnvironmentVariables(outputRoot));
            Directory.CreateDirectory(outputRoot);

            string baseName = "Agent_" + SanitizeFileComponent(host) + "_" + port.ToString(CultureInfo.InvariantCulture) +
                "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
            string folderName = baseName;
            int suffix = 2;
            while (Directory.Exists(Path.Combine(outputRoot, folderName)) ||
                   (request.CreateZip && File.Exists(Path.Combine(outputRoot, folderName + ".zip"))))
            {
                folderName = baseName + "_" + suffix.ToString(CultureInfo.InvariantCulture);
                suffix++;
            }

            string outputDir = Path.Combine(outputRoot, folderName);
            string zipPath = Path.Combine(outputRoot, folderName + ".zip");
            Directory.CreateDirectory(outputDir);
            try
            {
                File.WriteAllBytes(Path.Combine(outputDir, "FileManagerAgent.exe"), agentExecutable);
                File.WriteAllText(Path.Combine(outputDir, "agent.ini"),
                    BuildAgentIni(host, port, sharedFolder, displayName, token, fingerprint), new UTF8Encoding(true));
                File.WriteAllText(Path.Combine(outputDir, "agent.bat"), BuildAgentBat(), Encoding.ASCII);
                File.WriteAllText(Path.Combine(outputDir, "agent.vbs"), BuildAgentVbs(), Encoding.ASCII);
                File.WriteAllText(Path.Combine(outputDir, "README.txt"),
                    BuildPackageReadme(host, port, sharedFolder, displayName), new UTF8Encoding(true));

                AgentBuildResult result = new AgentBuildResult();
                result.OutputDirectory = outputDir;
                result.Host = host;
                result.Port = port;
                result.Files.AddRange(new string[] { "FileManagerAgent.exe", "agent.ini", "agent.bat", "agent.vbs", "README.txt" });

                if (request.CreateZip)
                {
                    ZipFile.CreateFromDirectory(outputDir, zipPath, CompressionLevel.Optimal, false);
                    result.ZipPath = zipPath;
                }
                return result;
            }
            catch
            {
                try { if (File.Exists(zipPath)) File.Delete(zipPath); } catch { }
                try { if (Directory.Exists(outputDir)) Directory.Delete(outputDir, true); } catch { }
                throw;
            }
        }

        private static string SanitizeFileComponent(string text)
        {
            char[] invalid = Path.GetInvalidFileNameChars();
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < text.Length && sb.Length < 40; i++)
            {
                char c = text[i];
                bool bad = c == ':' || Array.IndexOf(invalid, c) >= 0 || char.IsWhiteSpace(c);
                sb.Append(bad ? '_' : c);
            }
            string value = sb.ToString().Trim('.', '_');
            return value.Length == 0 ? "server" : value;
        }

        private static string BuildAgentIni(string host, int port, string sharedFolder, string displayName, string token, string fingerprint)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Remote File Manager - agent configuration (generated by the Builder)");
            sb.AppendLine("# Copy this folder only to computers you are authorised to manage.");
            sb.AppendLine("Host=" + host);
            sb.AppendLine("Port=" + port.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("Token=" + token);
            sb.AppendLine("CertSha256=" + fingerprint);
            sb.AppendLine("SharedFolder=" + sharedFolder);
            sb.AppendLine("DisplayName=" + displayName);
            sb.AppendLine("ReconnectSeconds=5");
            sb.AppendLine("AllowSystemPaths=true");
            return sb.ToString();
        }

        private static string BuildAgentBat()
        {
            return "@echo off\r\n" +
                   "setlocal\r\n" +
                   "cd /d \"%~dp0\"\r\n" +
                   "if not exist \"FileManagerAgent.exe\" (\r\n" +
                   "  echo FileManagerAgent.exe was not found next to this script.\r\n" +
                   "  pause\r\n" +
                   "  exit /b 1\r\n" +
                   ")\r\n" +
                   "start \"\" \"%~dp0FileManagerAgent.exe\" %*\r\n" +
                   "endlocal\r\n";
        }

        private static string BuildAgentVbs()
        {
            return "Option Explicit\r\n" +
                   "Dim fso, shell, dir, exePath\r\n" +
                   "Set fso = CreateObject(\"Scripting.FileSystemObject\")\r\n" +
                   "Set shell = CreateObject(\"WScript.Shell\")\r\n" +
                   "dir = fso.GetParentFolderName(WScript.ScriptFullName)\r\n" +
                   "exePath = fso.BuildPath(dir, \"FileManagerAgent.exe\")\r\n" +
                   "If Not fso.FileExists(exePath) Then\r\n" +
                   "  MsgBox \"FileManagerAgent.exe was not found next to this script.\", vbCritical, \"Remote File Manager\"\r\n" +
                   "  WScript.Quit 1\r\n" +
                   "End If\r\n" +
                   "shell.CurrentDirectory = dir\r\n" +
                   "shell.Run \"\"\"\" & exePath & \"\"\"\", 1, False\r\n";
        }

        private static string BuildPackageReadme(string host, int port, string sharedFolder, string displayName)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("حزمة وكيل مدير الملفات البعيد");
            sb.AppendLine("================================");
            sb.AppendLine();
            sb.AppendLine("عنوان الخادم (Host): " + host);
            sb.AppendLine("منفذ الاتصال (Port): " + port.ToString(CultureInfo.InvariantCulture));
            sb.AppendLine("المجلد المشترك: " + sharedFolder);
            sb.AppendLine("اسم الجهاز: " + (displayName.Length == 0 ? "تلقائي (اسم الجهاز\\المستخدم)" : displayName));
            sb.AppendLine();
            sb.AppendLine("طريقة التشغيل على الجهاز المُدار:");
            sb.AppendLine("1. انسخ محتويات هذه الحزمة إلى مجلد على الجهاز المصرّح لك بإدارته.");
            sb.AppendLine("2. شغّل agent.bat أو agent.vbs (أو FileManagerAgent.exe مباشرة).");
            sb.AppendLine("3. يجب أن يكون الجهاز قادرًا على الوصول إلى عنوان الخادم والمنفذ المذكورين أعلاه.");
            sb.AppendLine("4. عند اتصال الوكيل سيظهر الجهاز في قائمة «الأجهزة المتصلة» داخل الخادم.");
            sb.AppendLine();
            sb.AppendLine("ملاحظات:");
            sb.AppendLine("- ملف agent.ini يحتوي على المفتاح المشترك لبصمة الخادم؛ لا تشاركه مع جهات غير مصرّح لها.");
            sb.AppendLine("- إذا أعدت توليد مفاتيح الخادم (build.ps1 -RegenerateSecrets) فيجب إنشاء حزمة جديدة وإعادة نسخ agent.ini.");
            sb.AppendLine("- لإيقاف الوكيل: taskkill /IM FileManagerAgent.exe /F");
            sb.AppendLine("- الوكيل لا يضيف نفسه إلى بدء التشغيل ولا يثبت خدمة؛ شغّله يدويًا عند الحاجة.");
            sb.AppendLine("- المسارات السريعة (سطح المكتب، المستندات، التنزيلات، الملفات المؤقتة، الأقراص...) مفعّلة افتراضيًا.");
            sb.AppendLine("  لتقييد الوكيل على المجلد المشترك فقط ضع AllowSystemPaths=false في agent.ini.");
            sb.AppendLine("- قد يلزم السماح بمنفذ TCP " + port.ToString(CultureInfo.InvariantCulture) + " على جهاز الخادم في جدار الحماية.");
            sb.AppendLine();
            sb.AppendLine("استخدم هذه الأداة فقط على الأجهزة التي تملكها أو لديك تفويض صريح بإدارتها.");
            return sb.ToString();
        }
    }
}
