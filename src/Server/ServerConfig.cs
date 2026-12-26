using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace RemoteFileManager.Server
{
    internal sealed class ServerConfig
    {
        public string ListenAddress = "0.0.0.0";
        public int Port = ProtocolConstants.DefaultPort;
        public string CertificateFile = "server.pfx";
        public string CertificatePassword = string.Empty;
        public string Token = string.Empty;
        public string BaseDirectory = string.Empty;
        public string ConfigPath = string.Empty;

        public static ServerConfig Load(string baseDirectory, string configPath)
        {
            if (!File.Exists(configPath))
            {
                throw new FileNotFoundException("server.ini was not found.", configPath);
            }

            IniFile ini = IniFile.Load(configPath);
            ServerConfig config = new ServerConfig();
            config.BaseDirectory = baseDirectory;
            config.ConfigPath = configPath;
            config.ListenAddress = ini.Get("ListenAddress", "0.0.0.0").Trim();
            config.Port = ini.GetInt("Port", ProtocolConstants.DefaultPort, 1, 65535);
            config.CertificateFile = ini.Get("CertificateFile", "server.pfx").Trim();
            config.CertificatePassword = ini.Get("CertificatePassword", string.Empty);
            config.Token = ini.GetRequired("Token").Trim();
            if (config.Token.Length < 16) throw new InvalidDataException("Token in server.ini is too short.");
            if (config.CertificateFile.Length == 0) throw new InvalidDataException("CertificateFile in server.ini is empty.");
            return config;
        }

        /// <summary>
        /// Updates ListenAddress and Port in server.ini while preserving all other
        /// lines, comments and secrets. The file is replaced through a temporary file.
        /// </summary>
        public static void SaveListenEndpoint(string configPath, string listenAddress, int port)
        {
            if (string.IsNullOrEmpty(configPath) || !File.Exists(configPath))
            {
                throw new FileNotFoundException("server.ini was not found.", configPath);
            }
            string[] lines = File.ReadAllLines(configPath, Encoding.UTF8);
            List<string> output = new List<string>(lines);
            bool foundAddress = false;
            bool foundPort = false;
            for (int i = 0; i < output.Count; i++)
            {
                string trimmed = output[i].TrimStart();
                if (trimmed.StartsWith("#", StringComparison.Ordinal) || trimmed.StartsWith(";", StringComparison.Ordinal)) continue;
                if (trimmed.StartsWith("ListenAddress=", StringComparison.OrdinalIgnoreCase))
                {
                    output[i] = "ListenAddress=" + listenAddress;
                    foundAddress = true;
                }
                else if (trimmed.StartsWith("Port=", StringComparison.OrdinalIgnoreCase))
                {
                    output[i] = "Port=" + port.ToString(CultureInfo.InvariantCulture);
                    foundPort = true;
                }
            }
            if (!foundAddress) output.Add("ListenAddress=" + listenAddress);
            if (!foundPort) output.Add("Port=" + port.ToString(CultureInfo.InvariantCulture));

            string tempPath = configPath + ".tmp";
            File.WriteAllLines(tempPath, output.ToArray(), new UTF8Encoding(false));
            try
            {
                File.Replace(tempPath, configPath, null, true);
            }
            catch
            {
                File.Copy(tempPath, configPath, true);
                try { File.Delete(tempPath); } catch { }
            }
        }

        public X509Certificate2 LoadCertificate()
        {
            string certPath = Path.IsPathRooted(CertificateFile)
                ? CertificateFile
                : Path.Combine(BaseDirectory, CertificateFile);
            if (!File.Exists(certPath))
            {
                throw new FileNotFoundException("Server certificate file was not found: " + certPath, certPath);
            }
            X509Certificate2 certificate = new X509Certificate2(certPath, CertificatePassword, X509KeyStorageFlags.Exportable);
            if (!certificate.HasPrivateKey)
            {
                certificate.Dispose();
                throw new InvalidDataException("The server certificate does not contain a private key.");
            }
            return certificate;
        }
    }
}
