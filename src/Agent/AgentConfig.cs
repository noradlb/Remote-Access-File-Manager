using System;
using System.IO;
using System.Text;

namespace RemoteFileManager.Agent
{
    internal sealed class AgentConfig
    {
        public string Host = string.Empty;
        public int Port = ProtocolConstants.DefaultPort;
        public string Token = string.Empty;
        public string CertFingerprint = string.Empty;
        public string RootPath = string.Empty;
        public string DisplayName = string.Empty;
        public int ReconnectSeconds = 5;
        public bool AllowSystemPaths = true;
        public string ConfigPath = string.Empty;
        public ExecutionPolicy ExecPolicy;

        public static AgentConfig Load(string path)
        {
            if (!File.Exists(path))
            {
                throw new FileNotFoundException("agent.ini was not found next to the agent executable.", path);
            }

            IniFile ini = IniFile.Load(path);
            AgentConfig config = new AgentConfig();
            config.ConfigPath = path;
            config.Host = ini.GetRequired("Host").Trim();
            config.Port = ini.GetInt("Port", ProtocolConstants.DefaultPort, 1, 65535);
            config.Token = ini.GetRequired("Token").Trim();
            if (config.Token.Length < 16)
            {
                throw new InvalidDataException("Token in agent.ini is too short.");
            }

            config.CertFingerprint = SecurityUtil.NormalizeFingerprint(ini.GetRequired("CertSha256"));
            if (!SecurityUtil.IsHex(config.CertFingerprint, 64))
            {
                throw new InvalidDataException("CertSha256 in agent.ini must be a 64-character SHA-256 hex fingerprint.");
            }

            string shared = ini.Get("SharedFolder", @"%USERPROFILE%\RemoteFileManagerShared");
            shared = Environment.ExpandEnvironmentVariables(shared).Trim();
            if (shared.Length == 0) throw new InvalidDataException("SharedFolder in agent.ini is empty.");
            config.RootPath = NormalizeRoot(Path.GetFullPath(shared));

            string display = ini.Get("DisplayName", string.Empty);
            display = Environment.ExpandEnvironmentVariables(display).Trim();
            if (display.Length == 0)
            {
                display = Environment.MachineName + "\\" + Environment.UserName;
            }
            config.DisplayName = SanitizeDisplayName(display);
            config.ReconnectSeconds = ini.GetInt("ReconnectSeconds", 5, 1, 3600);
            string allowPaths = ini.Get("AllowSystemPaths", "true").Trim();
            config.AllowSystemPaths = !(allowPaths.Equals("false", StringComparison.OrdinalIgnoreCase) ||
                                        allowPaths == "0" ||
                                        allowPaths.Equals("no", StringComparison.OrdinalIgnoreCase));
            config.ExecPolicy = ExecutionPolicy.Load(ini);
            return config;
        }

        public static string NormalizeRoot(string fullPath)
        {
            string full = Path.GetFullPath(fullPath);
            string root = Path.GetPathRoot(full);
            if (root == null) throw new InvalidDataException("SharedFolder is not a valid absolute path.");
            if (full.Length > root.Length)
            {
                full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            return full;
        }

        public static string SanitizeDisplayName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "Windows agent";
            StringBuilder sb = new StringBuilder(name.Length);
            for (int i = 0; i < name.Length && sb.Length < 80; i++)
            {
                char c = name[i];
                sb.Append(char.IsControl(c) ? ' ' : c);
            }
            string result = sb.ToString().Trim();
            return result.Length == 0 ? "Windows agent" : result;
        }
    }
}
