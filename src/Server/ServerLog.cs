using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace RemoteFileManager.Server
{
    internal static class ServerLog
    {
        private static readonly object Sync = new object();
        private static string _path = string.Empty;

        public static void Init(string baseDirectory)
        {
            string candidate = Path.Combine(baseDirectory, "server.log");
            try
            {
                using (new FileStream(candidate, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                _path = candidate;
            }
            catch
            {
                try
                {
                    string fallbackDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "RemoteFileManager");
                    Directory.CreateDirectory(fallbackDir);
                    _path = Path.Combine(fallbackDir, "server.log");
                }
                catch
                {
                    _path = string.Empty;
                }
            }
        }

        public static void Write(string message)
        {
            lock (Sync)
            {
                try
                {
                    if (_path.Length == 0) return;
                    FileInfo info = new FileInfo(_path);
                    if (info.Exists && info.Length > 2 * 1024 * 1024)
                    {
                        string old = _path + ".old";
                        try
                        {
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(_path, old);
                        }
                        catch
                        {
                            // Keep appending if rotation is not possible.
                        }
                    }
                    File.AppendAllText(_path,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + message + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch
                {
                    // Logging must never crash the server.
                }
            }
        }
    }
}
