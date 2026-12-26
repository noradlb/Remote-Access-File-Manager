using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace RemoteFileManager.Agent
{
    internal static class Program
    {
        private const long MaxUploadBytes = 1099511627776L; // 1 TiB
        private static AgentConfig _config;
        private static RemoteFileSystem _fs;
        private static ExecutionPolicy _execPolicy;
        private static readonly Dictionary<string, RemoteFileSystem> _fsByLocation =
            new Dictionary<string, RemoteFileSystem>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<RemoteLocation> _locations = new List<RemoteLocation>();
        private static readonly object LogLock = new object();
        private static string _logPath = string.Empty;

        private static int Main(string[] args)
        {
            bool createdNew;
            using (Mutex mutex = new Mutex(true, @"Local\RemoteFileManagerAgent", out createdNew))
            {
                if (!createdNew) return 0; // Already running for this user session.

                try
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string configPath = Path.Combine(baseDir, "agent.ini");
                    for (int i = 0; i < args.Length - 1; i++)
                    {
                        if (string.Equals(args[i], "--config", StringComparison.OrdinalIgnoreCase))
                        {
                            configPath = args[i + 1];
                        }
                    }

                    InitLog(baseDir);
                    _config = AgentConfig.Load(configPath);
                    if (!Directory.Exists(_config.RootPath))
                    {
                        Directory.CreateDirectory(_config.RootPath);
                    }
                    _fs = new RemoteFileSystem(_config.RootPath);
                    _execPolicy = _config.ExecPolicy;
                    BuildLocations();

                    Log("Agent started. Server=" + _config.Host + ":" + _config.Port +
                        "; shared folder=" + _fs.Root + "; name=" + _config.DisplayName +
                        "; quick locations=" + _locations.Count + "; system paths=" + (_config.AllowSystemPaths ? "enabled" : "disabled") +
                        "; remote exec=" + (_execPolicy.Enabled ? "enabled" : "disabled"));
                    RunForever();
                }
                catch (Exception ex)
                {
                    Log("Fatal: " + ex);
                    return 1;
                }
                finally
                {
                    try { mutex.ReleaseMutex(); } catch { }
                }
            }
            return 0;
        }

        /// <summary>
        /// Builds the fixed allowlist of quick locations. The shared folder is always
        /// present; system paths are added only when AllowSystemPaths is enabled.
        /// No arbitrary path can be registered or requested.
        /// </summary>
        private static void BuildLocations()
        {
            _fsByLocation.Clear();
            _locations.Clear();
            AddLocation("shared", _fs);

            if (!_config.AllowSystemPaths) return;

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            AddLocationPath("desktop", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            AddLocationPath("documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
            if (!string.IsNullOrEmpty(userProfile))
            {
                AddLocationPath("downloads", Path.Combine(userProfile, "Downloads"));
            }
            try
            {
                AddLocationPath("temp", Path.GetTempPath());
            }
            catch
            {
                // Temp is optional.
            }
            AddLocationPath("userprofile", userProfile);
            AddLocationPath("appdata", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
            AddLocationPath("windows", Environment.GetFolderPath(Environment.SpecialFolder.Windows));
            AddLocationPath("programfiles", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));
            AddLocationPath("programfilesx86", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86));

            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    DriveInfo drive = drives[i];
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) continue;
                    string name = drive.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    string letter = name.Substring(0, 1).ToUpperInvariant();
                    AddLocationPath("drive:" + letter, drive.RootDirectory.FullName);
                }
            }
            catch
            {
                // Drive enumeration is best-effort.
            }
        }

        private static void AddLocationPath(string id, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            try
            {
                if (!Directory.Exists(path)) return;
                RemoteFileSystem fs = new RemoteFileSystem(path);
                AddLocation(id, fs);
            }
            catch
            {
                // Unavailable or invalid locations are skipped silently.
            }
        }

        private static void AddLocation(string id, RemoteFileSystem fs)
        {
            if (_fsByLocation.ContainsKey(id)) return;
            _fsByLocation[id] = fs;
            _locations.Add(new RemoteLocation(id, fs.Root));
        }

        private static void InitLog(string baseDir)
        {
            string candidate = Path.Combine(baseDir, "agent.log");
            try
            {
                using (new FileStream(candidate, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { }
                _logPath = candidate;
            }
            catch
            {
                string fallbackDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RemoteFileManager");
                Directory.CreateDirectory(fallbackDir);
                _logPath = Path.Combine(fallbackDir, "agent.log");
            }
        }

        private static void Log(string message)
        {
            lock (LogLock)
            {
                try
                {
                    if (_logPath.Length == 0) return;
                    FileInfo info = new FileInfo(_logPath);
                    if (info.Exists && info.Length > 2 * 1024 * 1024)
                    {
                        string old = _logPath + ".old";
                        try
                        {
                            if (File.Exists(old)) File.Delete(old);
                            File.Move(_logPath, old);
                        }
                        catch
                        {
                            // If rotation fails, keep appending to the current file.
                        }
                    }
                    File.AppendAllText(_logPath,
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + message + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch
                {
                    // Logging must never crash the agent.
                }
            }
        }

        private static void RunForever()
        {
            while (true)
            {
                try
                {
                    RunOnce();
                }
                catch (Exception ex)
                {
                    Log("Disconnected: " + ex.Message);
                }

                try
                {
                    Thread.Sleep(TimeSpan.FromSeconds(_config.ReconnectSeconds));
                }
                catch (ThreadInterruptedException)
                {
                    return;
                }
            }
        }

        private static void RunOnce()
        {
            string endpoint = _config.Host + ":" + _config.Port;
            using (TcpClient tcp = new TcpClient())
            {
                IAsyncResult ar = tcp.BeginConnect(_config.Host, _config.Port, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(10000))
                {
                    tcp.Close();
                    throw new TimeoutException("Connection to " + endpoint + " timed out.");
                }
                tcp.EndConnect(ar);
                tcp.NoDelay = true;
                tcp.ReceiveTimeout = 15000;
                tcp.SendTimeout = 15000;

                using (SslStream ssl = new SslStream(tcp.GetStream(), false,
                    new RemoteCertificateValidationCallback(ValidateServerCertificate)))
                {
                    ssl.ReadTimeout = 15000;
                    ssl.WriteTimeout = 15000;
                    ssl.AuthenticateAsClient("RemoteFileManager", null, ProtocolConstants.TlsProtocol, false);
                    Log("TLS established with " + endpoint + ".");

                    FrameCodec.WriteFrame(ssl, Frame.Request(1, "auth", _config.Token, _config.DisplayName));
                    Frame auth = FrameCodec.ReadFrame(ssl);
                    if (auth == null) throw new IOException("Server closed the connection during authentication.");
                    if (auth.Kind != ProtocolConstants.KindResponse || auth.Id != 1)
                    {
                        throw new InvalidDataException("Unexpected authentication response.");
                    }
                    if (!auth.Ok) throw new AuthenticationException(string.IsNullOrEmpty(auth.Error) ? "Authentication failed." : auth.Error);

                    Log("Authenticated. Serving shared folder and quick locations.");
                    ssl.ReadTimeout = 120000;
                    ssl.WriteTimeout = 60000;
                    SessionLoop(ssl);
                    Log("Connection closed by server.");
                }
            }
        }

        private static bool ValidateServerCertificate(object sender, X509Certificate certificate, X509Chain chain, SslPolicyErrors sslPolicyErrors)
        {
            bool ok = SecurityUtil.CertificateMatchesPin(certificate, _config.CertFingerprint);
            if (!ok) Log("Server certificate fingerprint mismatch; connection rejected.");
            return ok;
        }

        private static void SessionLoop(SslStream ssl)
        {
            while (true)
            {
                Frame request = FrameCodec.ReadFrame(ssl);
                if (request == null) return;
                if (request.Kind != ProtocolConstants.KindRequest)
                {
                    throw new InvalidDataException("Protocol error: expected a request frame.");
                }

                if (request.Command == "download")
                {
                    HandleDownload(ssl, request);
                    continue;
                }
                if (request.Command == "upload_start")
                {
                    HandleUpload(ssl, request);
                    continue;
                }
                if (request.Command == "preview")
                {
                    HandlePreview(ssl, request);
                    continue;
                }
                if (request.Command == "exec")
                {
                    HandleExec(ssl, request);
                    continue;
                }
                if (request.Command == "exec_capability")
                {
                    HandleExecCapability(ssl, request);
                    continue;
                }

                Frame response;
                try
                {
                    response = Dispatch(ssl, request);
                }
                catch (Exception ex)
                {
                    response = Frame.Response(request.Id, false, ErrorText(ex));
                }
                FrameCodec.WriteFrame(ssl, response);
            }
        }

        private static Frame Dispatch(SslStream ssl, Frame request)
        {
            switch (request.Command)
            {
                case "ping":
                    return Frame.Response(request.Id, true, string.Empty);

                case "locations":
                    return HandleLocations(request);

                case "list":
                    return HandleList(request);

                case "mkdir":
                {
                    string[] rest;
                    RemoteFileSystem fs = ResolveRequest(request, 1, out rest);
                    fs.CreateDirectory(rest[0]);
                    return Frame.Response(request.Id, true, string.Empty);
                }

                case "rename":
                {
                    string[] rest;
                    RemoteFileSystem fs = ResolveRequest(request, 2, out rest);
                    fs.Rename(rest[0], rest[1]);
                    return Frame.Response(request.Id, true, string.Empty);
                }

                case "delete":
                {
                    string[] rest;
                    RemoteFileSystem fs = ResolveRequest(request, 2, out rest);
                    if (rest[1] != "0" && rest[1] != "1")
                    {
                        throw new InvalidDataException("Invalid delete mode.");
                    }
                    fs.Delete(rest[0], rest[1] == "1");
                    return Frame.Response(request.Id, true, string.Empty);
                }

                default:
                    return Frame.Response(request.Id, false, "Unknown command: " + request.Command);
            }
        }

        private static Frame HandleLocations(Frame request)
        {
            List<string> args = new List<string>(1 + _locations.Count * 2);
            args.Add(_locations.Count.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < _locations.Count; i++)
            {
                args.Add(_locations[i].Id);
                args.Add(_locations[i].Path);
            }
            return Frame.Response(request.Id, true, string.Empty, args.ToArray());
        }

        private static Frame HandleList(Frame request)
        {
            string[] rest;
            RemoteFileSystem fs = ResolveRequest(request, 1, out rest);
            RemoteListing listing = fs.List(rest[0]);
            List<string> args = new List<string>(2 + listing.Entries.Count * 4);
            args.Add(listing.Truncated ? "1" : "0");
            args.Add(listing.Entries.Count.ToString(CultureInfo.InvariantCulture));
            for (int i = 0; i < listing.Entries.Count; i++)
            {
                RemoteEntry entry = listing.Entries[i];
                args.Add(entry.Name);
                args.Add(entry.IsDirectory ? "1" : "0");
                args.Add(entry.Size.ToString(CultureInfo.InvariantCulture));
                args.Add(entry.LastWriteUtcTicks.ToString(CultureInfo.InvariantCulture));
            }
            return Frame.Response(request.Id, true, string.Empty, args.ToArray());
        }

        private static void HandleDownload(SslStream ssl, Frame request)
        {
            string[] rest;
            RemoteFileSystem fs;
            try
            {
                fs = ResolveRequest(request, 1, out rest);
            }
            catch (Exception ex)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, ErrorText(ex)));
                return;
            }

            FileStream input;
            long length;
            try
            {
                input = fs.OpenRead(rest[0], out length);
            }
            catch (Exception ex)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, ErrorText(ex)));
                return;
            }

            using (input)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, true, string.Empty,
                    length.ToString(CultureInfo.InvariantCulture)));

                byte[] buffer = new byte[ProtocolConstants.ChunkSize];
                while (true)
                {
                    int read = input.Read(buffer, 0, buffer.Length);
                    if (read <= 0) break;
                    FrameCodec.WriteFrame(ssl, Frame.Chunk(request.Id, buffer, 0, read));
                }
                FrameCodec.WriteFrame(ssl, Frame.End(request.Id));
            }
        }

        /// <summary>
        /// Streams at most the requested number of bytes of a file for read-only preview.
        /// Frame args: [locationId?, relativePath, maxBytes].
        /// Response args: [sentBytes, truncated, totalFileLength] followed by chunks and End.
        /// </summary>
        private static void HandlePreview(SslStream ssl, Frame request)
        {
            string locationId;
            string relativePath;
            string maxBytesText;
            if (request.Args.Length == 2)
            {
                locationId = "shared";
                relativePath = request.Args[0];
                maxBytesText = request.Args[1];
            }
            else if (request.Args.Length == 3)
            {
                locationId = request.Args[0];
                relativePath = request.Args[1];
                maxBytesText = request.Args[2];
            }
            else
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false,
                    "preview received an invalid number of arguments."));
                return;
            }

            int maxBytes;
            if (!int.TryParse(maxBytesText, NumberStyles.None, CultureInfo.InvariantCulture, out maxBytes) ||
                maxBytes <= 0 || maxBytes > ProtocolConstants.PreviewMaxRequestBytes)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, "Invalid preview size."));
                return;
            }

            RemoteFileSystem fs;
            if (!_fsByLocation.TryGetValue(locationId ?? string.Empty, out fs))
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false,
                    "المسار السريع غير متاح على هذا الجهاز: " + locationId));
                return;
            }

            FileStream input;
            long length;
            try
            {
                input = fs.OpenRead(relativePath, out length);
            }
            catch (Exception ex)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, ErrorText(ex)));
                return;
            }

            using (input)
            {
                long toSend = Math.Min(length, (long)maxBytes);
                bool truncated = toSend < length;
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, true, string.Empty,
                    toSend.ToString(CultureInfo.InvariantCulture),
                    truncated ? "1" : "0",
                    length.ToString(CultureInfo.InvariantCulture)));

                byte[] buffer = new byte[ProtocolConstants.ChunkSize];
                long remaining = toSend;
                while (remaining > 0)
                {
                    int want = (int)Math.Min((long)buffer.Length, remaining);
                    int read = input.Read(buffer, 0, want);
                    if (read <= 0) break;
                    FrameCodec.WriteFrame(ssl, Frame.Chunk(request.Id, buffer, 0, read));
                    remaining -= read;
                }
                FrameCodec.WriteFrame(ssl, Frame.End(request.Id));
            }
        }

        private static void HandleUpload(SslStream ssl, Frame request)
        {
            string[] rest;
            RemoteFileSystem fs;
            try
            {
                fs = ResolveRequest(request, 2, out rest);
            }
            catch (Exception ex)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, ErrorText(ex)));
                return;
            }

            long declaredLength;
            if (!long.TryParse(rest[1], NumberStyles.None, CultureInfo.InvariantCulture, out declaredLength) ||
                declaredLength < 0 || declaredLength > MaxUploadBytes)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, "Invalid upload length."));
                return;
            }

            FileStream output;
            string finalPath;
            string tempPath;
            try
            {
                output = fs.BeginUpload(rest[0], out finalPath, out tempPath);
            }
            catch (Exception ex)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, ErrorText(ex)));
                return;
            }

            // From here on the client is expected to send chunks. If anything fails,
            // throw and let the connection close so the partial upload is unambiguous.
            FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, true, string.Empty));
            long received = 0;
            bool committed = false;
            try
            {
                using (output)
                {
                    while (true)
                    {
                        Frame frame = FrameCodec.ReadFrame(ssl);
                        if (frame == null) throw new EndOfStreamException("Connection closed during upload.");
                        if (frame.Id != request.Id) throw new InvalidDataException("Upload frame ID mismatch.");

                        if (frame.Kind == ProtocolConstants.KindChunk)
                        {
                            received += frame.Count;
                            if (received > declaredLength) throw new InvalidDataException("Upload exceeded its declared size.");
                            output.Write(frame.Data, 0, frame.Count);
                        }
                        else if (frame.Kind == ProtocolConstants.KindEnd)
                        {
                            break;
                        }
                        else
                        {
                            throw new InvalidDataException("Unexpected frame during upload.");
                        }
                    }
                    if (received != declaredLength) throw new InvalidDataException("Upload size does not match the declared length.");
                    output.Flush(true);
                }

                fs.CommitUpload(tempPath, finalPath);
                committed = true;
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, true, string.Empty));
            }
            finally
            {
                if (!committed) fs.TryDeleteFile(tempPath);
            }
        }

        /// <summary>
        /// Accepts both the legacy frame form (arguments only, implicitly the shared
        /// folder) and the location-aware form (location id followed by arguments).
        /// </summary>
        private static RemoteFileSystem ResolveRequest(Frame request, int legacyArgCount, out string[] rest)
        {
            string locationId;
            if (request.Args.Length == legacyArgCount)
            {
                locationId = "shared";
                rest = request.Args;
            }
            else if (request.Args.Length == legacyArgCount + 1)
            {
                locationId = request.Args[0];
                rest = new string[legacyArgCount];
                Array.Copy(request.Args, 1, rest, 0, legacyArgCount);
            }
            else
            {
                throw new InvalidOperationException(request.Command + " received an invalid number of arguments.");
            }

            RemoteFileSystem fs;
            if (!_fsByLocation.TryGetValue(locationId ?? string.Empty, out fs))
            {
                throw new InvalidOperationException("المسار السريع غير متاح على هذا الجهاز: " + locationId);
            }
            return fs;
        }

        /// <summary>
        /// Reports whether remote execution is enabled on this agent and
        /// which shells are available, so the server can show/hide the UI.
        /// </summary>
        private static void HandleExecCapability(SslStream ssl, Frame request)
        {
            string enabled = _execPolicy.Enabled ? "1" : "0";
            string ps = _execPolicy.AllowPowerShell ? "1" : "0";
            string cmd = _execPolicy.AllowCmd ? "1" : "0";
            string maxTimeout = _execPolicy.MaxTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
            string defaultTimeout = _execPolicy.DefaultTimeoutSeconds.ToString(CultureInfo.InvariantCulture);
            FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, true, string.Empty,
                enabled, ps, cmd, maxTimeout, defaultTimeout));
        }

        /// <summary>
        /// Executes a command in a sandboxed process and returns the result.
        /// Frame args: [shell, command, timeoutSeconds]
        /// Response args: [exitCode, timedOut, truncated, output]
        /// </summary>
        private static void HandleExec(SslStream ssl, Frame request)
        {
            if (request.Args.Length < 2 || request.Args.Length > 3)
            {
                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false,
                    "أمر exec يحتاج على الأقل shell و command."));
                return;
            }

            string shell = request.Args[0];
            string command = request.Args[1];
            int timeout = _execPolicy.DefaultTimeoutSeconds;
            if (request.Args.Length == 3)
            {
                int.TryParse(request.Args[2], NumberStyles.None, CultureInfo.InvariantCulture, out timeout);
            }

            Log("Exec request: shell=" + shell + "; timeout=" + timeout + "s; command=" + TruncateForLog(command, 200));

            using (RemoteExecutor executor = new RemoteExecutor(_execPolicy, _fs.Root))
            {
                ExecutionResult result;
                try
                {
                    result = executor.Execute(command, shell, timeout);
                }
                catch (Exception ex)
                {
                    Log("Exec error: " + ex.Message);
                    FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, "خطأ في التنفيذ: " + ex.Message));
                    return;
                }

                if (!string.IsNullOrEmpty(result.ErrorMessage) && !result.Success && result.Output.Length == 0)
                {
                    Log("Exec blocked: " + result.ErrorMessage);
                    FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, false, result.ErrorMessage));
                    return;
                }

                Log("Exec completed: exitCode=" + result.ExitCode +
                    "; timedOut=" + result.TimedOut +
                    "; truncated=" + result.Truncated +
                    "; outputLength=" + result.Output.Length);

                string outputText = result.Output ?? string.Empty;
                if (!string.IsNullOrEmpty(result.ErrorMessage))
                {
                    outputText = outputText + "\n" + result.ErrorMessage;
                }

                // Limit output size in the frame
                if (outputText.Length > ProtocolConstants.ExecMaxOutputBytes / 2)
                {
                    outputText = outputText.Substring(0, ProtocolConstants.ExecMaxOutputBytes / 2) +
                        "\n--- تم قطع المخرجات ---";
                }

                FrameCodec.WriteFrame(ssl, Frame.Response(request.Id, result.Success, string.Empty,
                    result.ExitCode.ToString(CultureInfo.InvariantCulture),
                    result.TimedOut ? "1" : "0",
                    result.Truncated ? "1" : "0",
                    outputText));
            }
        }

        private static string TruncateForLog(string text, int max)
        {
            if (string.IsNullOrEmpty(text) || text.Length <= max) return text ?? string.Empty;
            return text.Substring(0, max) + "...";
        }

        private static string ErrorText(Exception ex)
        {
            string text = ex.Message;
            if (string.IsNullOrWhiteSpace(text)) text = ex.GetType().Name;
            if (text.Length > 2000) text = text.Substring(0, 2000);
            return text;
        }
    }
}
