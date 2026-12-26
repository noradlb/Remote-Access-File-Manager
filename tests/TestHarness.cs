using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using RemoteFileManager;
using RemoteFileManager.Server;

namespace RemoteFileManager.Tests
{
    internal static class TestHarness
    {
        private static int _passed;
        private static int _failed;
        private static ClientSession _session;
        private static readonly ManualResetEventSlim ConnectedEvent = new ManualResetEventSlim(false);
        private static string _shared;
        private static string _testDir;
        private static string _outside;
        private static Process _agentProcess;

        private static int Main(string[] args)
        {
            string distDir = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.GetFullPath("dist");
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            ServerEngine engine = null;
            string junction = null;

            try
            {
                Console.WriteLine("Dist: " + distDir);
                _testDir = Path.Combine(Path.GetTempPath(), "rfm-test-" + Guid.NewGuid().ToString("N"));
                _shared = Path.Combine(_testDir, "shared");
                _outside = Path.Combine(_testDir, "outside");
                string downloads = Path.Combine(_testDir, "downloads");
                string agentDir = Path.Combine(_testDir, "agent");
                Directory.CreateDirectory(_shared);
                Directory.CreateDirectory(_outside);
                Directory.CreateDirectory(downloads);
                Directory.CreateDirectory(agentDir);
                File.WriteAllText(Path.Combine(_outside, "secret.txt"), "top secret", Encoding.UTF8);

                IniFile prodServer = IniFile.Load(Path.Combine(distDir, "server.ini"));
                IniFile prodAgent = IniFile.Load(Path.Combine(distDir, "agent.ini"));
                string token = prodServer.GetRequired("Token");
                string certPassword = prodServer.GetRequired("CertificatePassword");
                string fingerprint = SecurityUtil.NormalizeFingerprint(prodAgent.GetRequired("CertSha256"));
                string certPath = Path.Combine(distDir, prodServer.Get("CertificateFile", "server.pfx"));
                int port = GetFreePort();

                string testServerIni = Path.Combine(_testDir, "server.ini");
                File.WriteAllLines(testServerIni, new string[]
                {
                    "ListenAddress=127.0.0.1",
                    "Port=" + port.ToString(CultureInfo.InvariantCulture),
                    "CertificateFile=" + certPath,
                    "CertificatePassword=" + certPassword,
                    "Token=" + token
                }, Encoding.UTF8);

                string testAgentIni = Path.Combine(agentDir, "agent.ini");
                WriteAgentIni(testAgentIni, port, token, fingerprint, _shared, "TestAgent");
                string agentExe = Path.Combine(agentDir, "FileManagerAgent.exe");
                File.Copy(Path.Combine(distDir, "FileManagerAgent.exe"), agentExe, true);

                ServerLog.Init(_testDir);
                ServerConfig config = ServerConfig.Load(_testDir, testServerIni);
                engine = new ServerEngine(config);
                int connectCount = 0;
                engine.ClientConnected += delegate(ClientSession s)
                {
                    Interlocked.Increment(ref connectCount);
                    _session = s;
                    ConnectedEvent.Set();
                };
                engine.Start();

                _agentProcess = StartAgent(agentExe, agentDir);
                Check("agent connects and authenticates", ConnectedEvent.Wait(15000) && _session != null);
                if (_session == null) throw new Exception("Agent did not connect; see server.log/agent.log.");

                ClientSession session = _session;

                // Basic listing.
                RemoteListing root = session.List("");
                Check("root listing is empty initially", root.Entries.Count == 0 && !root.Truncated);

                // Create directory.
                session.MakeDirectory("sub");
                Check("mkdir creates a folder", Directory.Exists(Path.Combine(_shared, "sub")));
                Check("mkdir duplicate is rejected",
                    Throws<RemoteException>(delegate { session.MakeDirectory("sub"); }));

                // Upload text + binary files.
                string helloLocal = Path.Combine(_testDir, "hello.txt");
                string helloText = "Hello from the test harness.\r\nسطر عربي للتحقق من UTF-8.\r\n";
                File.WriteAllText(helloLocal, helloText, new UTF8Encoding(false));
                session.Upload(helloLocal, "hello.txt", null);
                Check("upload text file", File.Exists(Path.Combine(_shared, "hello.txt")) &&
                    File.ReadAllText(Path.Combine(_shared, "hello.txt"), Encoding.UTF8) == helloText);

                byte[] binary = new byte[350000];
                new Random(12345).NextBytes(binary);
                string binaryLocal = Path.Combine(_testDir, "data.bin");
                File.WriteAllBytes(binaryLocal, binary);
                session.Upload(binaryLocal, "sub\\data.bin", null);
                Check("upload multi-chunk binary file", FilesEqual(binaryLocal, Path.Combine(_shared, "sub", "data.bin")));

                // Zero-byte file.
                string emptyLocal = Path.Combine(_testDir, "empty.dat");
                File.WriteAllBytes(emptyLocal, new byte[0]);
                session.Upload(emptyLocal, "empty.dat", null);
                Check("upload zero-byte file", File.Exists(Path.Combine(_shared, "empty.dat")) &&
                    new FileInfo(Path.Combine(_shared, "empty.dat")).Length == 0);

                // Listing metadata.
                root = session.List("");
                RemoteEntry helloEntry = Find(root, "hello.txt");
                RemoteEntry subEntry = Find(root, "sub");
                RemoteEntry emptyEntry = Find(root, "empty.dat");
                Check("root listing entries and metadata", root.Entries.Count == 3 && helloEntry != null && subEntry != null &&
                    subEntry.IsDirectory && helloEntry.Size == new FileInfo(helloLocal).Length &&
                    emptyEntry != null && emptyEntry.Size == 0 && !helloEntry.IsDirectory);
                Check("entries are sorted folders-first then by name", root.Entries[0].Name == "sub" &&
                    root.Entries[1].Name == "empty.dat" && root.Entries[2].Name == "hello.txt");

                RemoteListing subListing = session.List("sub");
                Check("subfolder listing", subListing.Entries.Count == 1 && subListing.Entries[0].Name == "data.bin" &&
                    subListing.Entries[0].Size == binary.Length);

                // Downloads.
                string downloadHello = Path.Combine(downloads, "hello.txt");
                List<long> progressValues = new List<long>();
                session.Download("hello.txt", downloadHello, delegate(long done, long total) { progressValues.Add(done); });
                Check("download text file", File.Exists(downloadHello) &&
                    File.ReadAllText(downloadHello, Encoding.UTF8) == helloText);
                Check("download reports progress up to total", progressValues.Count >= 2 &&
                    progressValues[0] == 0 && progressValues[progressValues.Count - 1] == new FileInfo(helloLocal).Length);

                string downloadBinary = Path.Combine(downloads, "data.bin");
                session.Download("sub\\data.bin", downloadBinary, null);
                Check("download multi-chunk binary file", FilesEqual(binaryLocal, downloadBinary));

                File.WriteAllText(downloadHello, "old content that must be replaced", Encoding.UTF8);
                session.Download("hello.txt", downloadHello, null);
                Check("download overwrites an existing local file atomically", File.ReadAllText(downloadHello, Encoding.UTF8) == helloText);
                Check("no .part temp files remain after download",
                    Directory.GetFiles(downloads, "*.part").Length == 0 && Directory.GetFiles(downloads, ".*.part").Length == 0);

                string downloadEmpty = Path.Combine(downloads, "empty.dat");
                session.Download("empty.dat", downloadEmpty, null);
                Check("download zero-byte file", File.Exists(downloadEmpty) && new FileInfo(downloadEmpty).Length == 0);

                Check("download folder is rejected",
                    Throws<RemoteException>(delegate { session.Download("sub", Path.Combine(downloads, "sub.out"), null); }));

                // ---- Read-only preview (bounded, in-memory) --------------------
                long helloBytes = Encoding.UTF8.GetByteCount(helloText);
                RemotePreview textPreview = session.Preview("shared", "hello.txt", 1024);
                Check("preview returns the exact file bytes without truncation",
                    textPreview.Data.Length == helloBytes && !textPreview.Truncated &&
                    textPreview.TotalSize == helloBytes &&
                    Encoding.UTF8.GetString(textPreview.Data) == helloText);
                RemotePreview cappedPreview = session.Preview("shared", "hello.txt", 5);
                Check("preview honors the byte cap and reports truncation",
                    cappedPreview.Data.Length == 5 && cappedPreview.Truncated &&
                    cappedPreview.TotalSize == helloBytes &&
                    Encoding.UTF8.GetString(cappedPreview.Data) == "Hello");
                RemotePreview emptyPreview = session.Preview("shared", "empty.dat", 1024);
                Check("preview supports zero-byte files",
                    emptyPreview.Data.Length == 0 && emptyPreview.TotalSize == 0 && !emptyPreview.Truncated);
                Check("preview of a folder is rejected",
                    Throws<RemoteException>(delegate { session.Preview("shared", "sub", 1024); }));
                Check("preview of a missing file is rejected",
                    Throws<RemoteException>(delegate { session.Preview("shared", "missing.txt", 1024); }));
                Check("preview traversal is rejected",
                    Throws<RemoteException>(delegate { session.Preview("shared", "..\\outside\\secret.txt", 1024); }));
                Check("preview of an unknown quick location is rejected",
                    Throws<RemoteException>(delegate { session.Preview("does-not-exist", "hello.txt", 1024); }));
                Check("preview rejects an oversized request on the client",
                    Throws<ArgumentOutOfRangeException>(delegate
                    {
                        session.Preview("shared", "hello.txt", ProtocolConstants.PreviewMaxRequestBytes + 1);
                    }));

                // Rename files and folders (including Unicode and case-only rename).
                session.Rename("hello.txt", "ملف مرحبا.txt");
                Check("rename to Arabic filename", File.Exists(Path.Combine(_shared, "ملف مرحبا.txt")) &&
                    !File.Exists(Path.Combine(_shared, "hello.txt")));

                File.WriteAllText(Path.Combine(_testDir, "case.txt"), "case", Encoding.UTF8);
                session.Upload(Path.Combine(_testDir, "case.txt"), "case.txt", null);
                session.Rename("case.txt", "CASE.TXT");
                string[] caseFiles = Directory.GetFiles(_shared, "CASE.TXT");
                Check("case-only rename", caseFiles.Length == 1 && Path.GetFileName(caseFiles[0]) == "CASE.TXT" &&
                    File.ReadAllText(caseFiles[0], Encoding.UTF8) == "case");

                session.Rename("sub", "sub2");
                Check("rename folder", Directory.Exists(Path.Combine(_shared, "sub2")) &&
                    !Directory.Exists(Path.Combine(_shared, "sub")) && session.List("sub2").Entries.Count == 1);

                Check("rename to existing name is rejected",
                    Throws<RemoteException>(delegate { session.Rename("CASE.TXT", "empty.dat"); }));
                Check("rename to invalid name is rejected",
                    Throws<RemoteException>(delegate { session.Rename("CASE.TXT", "bad:name.txt"); }));

                // Overwrite upload through temp + replace.
                File.WriteAllText(Path.Combine(_testDir, "case2.txt"), "case v2", Encoding.UTF8);
                session.Upload(Path.Combine(_testDir, "case2.txt"), "CASE.TXT", null);
                Check("overwrite upload replaces existing file", File.ReadAllText(caseFiles[0], Encoding.UTF8) == "case v2");
                Check("no temp upload files remain", Directory.GetFiles(_shared, ".rfm-*").Length == 0 &&
                    Directory.GetFiles(Path.Combine(_shared, "sub2"), ".rfm-*").Length == 0);

                // Unicode folder names.
                session.MakeDirectory("مجلد عربي");
                session.Upload(helloLocal, "مجلد عربي\\ملف.txt", null);
                Check("Arabic folder and file names", File.Exists(Path.Combine(_shared, "مجلد عربي", "ملف.txt")) &&
                    session.List("مجلد عربي").Entries.Count == 1);

                // Traversal and root protection.
                Check("list traversal '..' rejected", Throws<RemoteException>(delegate { session.List(".."); }));
                Check("list traversal '..\\outside' rejected", Throws<RemoteException>(delegate { session.List("..\\outside"); }));
                Check("list mixed traversal rejected", Throws<RemoteException>(delegate { session.List("sub2/../../outside"); }));
                Check("absolute path rejected", Throws<RemoteException>(delegate { session.List("C:\\Windows"); }));
                Check("mkdir traversal rejected", Throws<RemoteException>(delegate { session.MakeDirectory("..\\evil"); }));
                Check("rename traversal rejected", Throws<RemoteException>(delegate { session.Rename("CASE.TXT", "..\\evil.txt"); }));
                Check("delete root rejected", Throws<RemoteException>(delegate { session.Delete("", true); }));
                Check("delete traversal rejected", Throws<RemoteException>(delegate { session.Delete("..", true); }));
                Check("download traversal rejected", Throws<RemoteException>(delegate
                {
                    session.Download("..\\outside\\secret.txt", Path.Combine(downloads, "secret.txt"), null);
                }));
                Check("upload traversal rejected", Throws<RemoteException>(delegate
                {
                    session.Upload(helloLocal, "..\\evil.txt", null);
                }));
                Check("no files escaped the shared folder", !File.Exists(Path.Combine(_testDir, "evil.txt")) &&
                    !File.Exists(Path.Combine(_outside, "evil.txt")) &&
                    !File.Exists(Path.Combine(downloads, "secret.txt")));
                Check("upload onto an existing folder name rejected", Throws<RemoteException>(delegate
                {
                    session.Upload(helloLocal, "sub2", null);
                }));
                Check("reserved name rejected", Throws<RemoteException>(delegate { session.MakeDirectory("CON"); }));
                Check("session remains usable after rejected operations", session.List("").Entries.Count >= 4);

                // Junction / symlink escape protection.
                junction = Path.Combine(_shared, "link");
                if (CreateJunction(junction, _outside))
                {
                    bool hidden = Find(session.List(""), "link") == null;
                    Check("junction is not listed", hidden);
                    Check("listing through junction rejected", Throws<RemoteException>(delegate { session.List("link"); }));
                    Check("download through junction rejected", Throws<RemoteException>(delegate
                    {
                        session.Download("link\\secret.txt", Path.Combine(downloads, "junction-secret.txt"), null);
                    }));
                    Check("preview through junction rejected", Throws<RemoteException>(delegate
                    {
                        session.Preview("shared", "link\\secret.txt", 1024);
                    }));
                    Check("mkdir through junction rejected", Throws<RemoteException>(delegate { session.MakeDirectory("link\\newdir"); }));
                    RemoveJunction(junction);
                    junction = null;
                }
                else
                {
                    Console.WriteLine("  (skipped junction test: mklink /J failed)");
                }

                // Delete behavior.
                session.MakeDirectory("nonempty");
                session.Upload(helloLocal, "nonempty\\file.txt", null);
                Check("non-recursive delete of non-empty folder rejected",
                    Throws<RemoteException>(delegate { session.Delete("nonempty", false); }) &&
                    Directory.Exists(Path.Combine(_shared, "nonempty")));
                session.Delete("nonempty", true);
                Check("recursive delete removes folder tree", !Directory.Exists(Path.Combine(_shared, "nonempty")));
                session.Delete("CASE.TXT", false);
                Check("file delete", !File.Exists(Path.Combine(_shared, "CASE.TXT")));
                Check("deleting a missing item is rejected",
                    Throws<RemoteException>(delegate { session.Delete("CASE.TXT", false); }));
                session.Delete("مجلد عربي", true);
                session.Delete("sub2", true);
                session.Delete("empty.dat", false);
                session.Delete("ملف مرحبا.txt", false);
                root = session.List("");
                Check("shared folder is empty after cleanup", root.Entries.Count == 0);

                // Reconnect behavior.
                ConnectedEvent.Reset();
                _session = null;
                int before = connectCount;
                session.Close("test requested disconnect");
                Check("agent reconnects after disconnect", ConnectedEvent.Wait(15000) && _session != null &&
                    connectCount == before + 1);
                session = _session;
                Check("new session works after reconnect", session.List("").Entries.Count == 0);

                // ---- Quick system locations ------------------------------------
                string quickFolder = "0_rfm_quick_" + Guid.NewGuid().ToString("N").Substring(0, 8);
                string quickLocal = Path.Combine(_testDir, "quick.txt");
                File.WriteAllText(quickLocal, "quick location test", Encoding.UTF8);
                List<RemoteLocation> quickLocations = session.GetLocations();
                RemoteLocation sharedLocation = FindLocation(quickLocations, "shared");
                RemoteLocation desktopLocation = FindLocation(quickLocations, "desktop");
                RemoteLocation tempLocation = FindLocation(quickLocations, "temp");
                Check("agent reports shared, desktop and temp quick locations",
                    sharedLocation != null && desktopLocation != null && tempLocation != null);
                if (tempLocation != null)
                {
                    string quickTempDir = Path.Combine(tempLocation.Path, quickFolder);
                    session.MakeDirectory("temp", quickFolder);
                    Check("mkdir works inside the Temp quick location", Directory.Exists(quickTempDir));

                    session.Upload(quickLocal, "temp", quickFolder + "\\quick.txt", null);
                    string quickRemote = Path.Combine(quickTempDir, "quick.txt");
                    Check("upload works inside the Temp quick location",
                        File.Exists(quickRemote) && File.ReadAllText(quickRemote, Encoding.UTF8) == "quick location test");

                    RemotePreview quickPreview = session.Preview("temp", quickFolder + "\\quick.txt", 1024);
                    Check("preview works inside the Temp quick location",
                        Encoding.UTF8.GetString(quickPreview.Data).TrimStart('\uFEFF') == "quick location test" &&
                        !quickPreview.Truncated && quickPreview.TotalSize == new FileInfo(quickRemote).Length);

                    RemoteListing quickListing = session.List("temp", quickFolder);
                    Check("list works inside the Temp quick location",
                        quickListing.Entries.Count == 1 && quickListing.Entries[0].Name == "quick.txt");

                    string quickDownloaded = Path.Combine(_testDir, "quick-downloaded.txt");
                    session.Download("temp", quickFolder + "\\quick.txt", quickDownloaded, null);
                    Check("download works inside the Temp quick location",
                        File.Exists(quickDownloaded) && File.ReadAllText(quickDownloaded, Encoding.UTF8) == "quick location test");

                    session.Rename("temp", quickFolder + "\\quick.txt", "renamed.txt");
                    Check("rename works inside the Temp quick location",
                        File.Exists(Path.Combine(quickTempDir, "renamed.txt")) && !File.Exists(quickRemote));

                    Check("traversal outside a quick location root is rejected",
                        Throws<RemoteException>(delegate { session.List("temp", ".."); }));
                    Check("a quick location root cannot be deleted",
                        Throws<RemoteException>(delegate { session.Delete("temp", "", true); }));

                    session.Delete("temp", quickFolder, true);
                    Check("recursive delete works inside the Temp quick location", !Directory.Exists(quickTempDir));
                }
                Check("unknown quick location is rejected",
                    Throws<RemoteException>(delegate { session.List("does-not-exist", ""); }));
                Check("legacy shared-folder calls still work", session.List("").Entries.Count == 0);

                // Wrong-token agent must be refused. Stop the good agent first (single-instance mutex).
                StopAgent();
                Thread.Sleep(300);
                string badAgentDir = Path.Combine(_testDir, "badagent");
                Directory.CreateDirectory(badAgentDir);
                string badAgentExe = Path.Combine(badAgentDir, "FileManagerAgent.exe");
                File.Copy(Path.Combine(distDir, "FileManagerAgent.exe"), badAgentExe, true);
                WriteAgentIni(Path.Combine(badAgentDir, "agent.ini"), port, new string('0', 64), fingerprint, _shared, "BadAgent");
                int countBeforeBad = connectCount;
                Process badProcess = StartAgent(badAgentExe, badAgentDir);
                Thread.Sleep(3000);
                Check("wrong token is rejected", connectCount == countBeforeBad);
                StopProcess(badProcess);
                StopAgent();

                // Wrong certificate pin must also be refused.
                string badPinDir = Path.Combine(_testDir, "badpin");
                Directory.CreateDirectory(badPinDir);
                string badPinExe = Path.Combine(badPinDir, "FileManagerAgent.exe");
                File.Copy(Path.Combine(distDir, "FileManagerAgent.exe"), badPinExe, true);
                WriteAgentIni(Path.Combine(badPinDir, "agent.ini"), port, token, new string('A', 64), _shared, "BadPin");
                int countBeforePin = connectCount;
                Process badPinProcess = StartAgent(badPinExe, badPinDir);
                Thread.Sleep(3000);
                Check("wrong certificate pin is rejected", connectCount == countBeforePin);
                StopProcess(badPinProcess);

                string serverLog = File.ReadAllText(Path.Combine(_testDir, "server.log"), Encoding.UTF8);
                Check("server log records authentication failure", serverLog.Contains("Authentication failed"));

                RunBuilderTests(distDir, token, fingerprint);
            }
            catch (Exception ex)
            {
                _failed++;
                Console.WriteLine("FATAL: " + ex);
            }
            finally
            {
                StopAgent();
                if (engine != null) { try { engine.Dispose(); } catch { } }
                try
                {
                    if (junction != null) RemoveJunction(junction);
                    if (_testDir != null && Directory.Exists(_testDir)) Directory.Delete(_testDir, true);
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Cleanup warning: " + ex.Message);
                }
            }

            Console.WriteLine();
            Console.WriteLine("Passed: " + _passed + ", Failed: " + _failed);
            return _failed == 0 ? 0 : 1;
        }

        private static void RunBuilderTests(string distDir, string token, string fingerprint)
        {
            string root = Path.Combine(Path.GetTempPath(), "rfm-builder-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                byte[] template = File.ReadAllBytes(Path.Combine(distDir, "FileManagerAgent.exe"));
                AgentBuildRequest request = new AgentBuildRequest();
                request.Host = "192.168.1.50";
                request.Port = 4545;
                request.DisplayName = "جهاز اختبار Builder";
                request.SharedFolder = "D:\\SharedFiles";
                request.OutputRoot = root;
                request.CreateZip = true;

                AgentBuildResult result = AgentBuilder.Build(request, template, token, fingerprint);
                Check("builder creates an output folder and zip", Directory.Exists(result.OutputDirectory) && File.Exists(result.ZipPath));
                string rootPrefix = Path.GetFullPath(root).TrimEnd('\\') + "\\";
                Check("builder output is inside the selected root", Path.GetFullPath(result.OutputDirectory).StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetFullPath(result.ZipPath).StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase));

                string[] expectedFiles = new string[] { "FileManagerAgent.exe", "agent.ini", "agent.bat", "agent.vbs", "README.txt" };
                bool allFiles = result.Files.Count == expectedFiles.Length;
                for (int i = 0; i < expectedFiles.Length; i++)
                {
                    string path = Path.Combine(result.OutputDirectory, expectedFiles[i]);
                    allFiles &= File.Exists(path) && new FileInfo(path).Length > 0;
                }
                Check("builder writes all five package files", allFiles);
                Check("builder copies the agent template unchanged",
                    FilesEqual(Path.Combine(result.OutputDirectory, "FileManagerAgent.exe"), Path.Combine(distDir, "FileManagerAgent.exe")));

                IniFile ini = IniFile.Load(Path.Combine(result.OutputDirectory, "agent.ini"));
                Check("builder agent.ini contains requested host, port, name and shared folder",
                    ini.Get("Host", "") == "192.168.1.50" && ini.Get("Port", "") == "4545" &&
                    ini.Get("DisplayName", "") == "جهاز اختبار Builder" && ini.Get("SharedFolder", "") == "D:\\SharedFiles" &&
                    ini.Get("AllowSystemPaths", "") == "true");
                Check("builder agent.ini uses the server token and certificate pin",
                    SecurityUtil.FixedTimeEquals(ini.Get("Token", ""), token) &&
                    SecurityUtil.NormalizeFingerprint(ini.Get("CertSha256", "")) == SecurityUtil.NormalizeFingerprint(fingerprint));
                Check("builder launchers reference the agent executable",
                    File.ReadAllText(Path.Combine(result.OutputDirectory, "agent.bat"), Encoding.ASCII).Contains("FileManagerAgent.exe") &&
                    File.ReadAllText(Path.Combine(result.OutputDirectory, "agent.vbs"), Encoding.ASCII).Contains("FileManagerAgent.exe"));
                Check("builder readme mentions the selected endpoint",
                    File.ReadAllText(Path.Combine(result.OutputDirectory, "README.txt"), Encoding.UTF8).Contains("192.168.1.50") &&
                    File.ReadAllText(Path.Combine(result.OutputDirectory, "README.txt"), Encoding.UTF8).Contains("4545"));

                bool zipOk = false;
                using (ZipArchive zip = ZipFile.OpenRead(result.ZipPath))
                {
                    zipOk = zip.Entries.Count == 5;
                    for (int i = 0; i < expectedFiles.Length; i++)
                    {
                        bool found = false;
                        for (int j = 0; j < zip.Entries.Count; j++)
                        {
                            if (string.Equals(zip.Entries[j].FullName, expectedFiles[i], StringComparison.OrdinalIgnoreCase)) { found = true; break; }
                        }
                        zipOk &= found;
                    }
                }
                Check("builder zip contains the five package files", zipOk);

                // A second build must not collide and must honour CreateZip=false.
                AgentBuildRequest second = new AgentBuildRequest();
                second.Host = "127.0.0.1";
                second.Port = 4546;
                second.DisplayName = "";
                second.SharedFolder = "";
                second.OutputRoot = root;
                second.CreateZip = false;
                AgentBuildResult result2 = AgentBuilder.Build(second, template, token, fingerprint);
                IniFile ini2 = IniFile.Load(Path.Combine(result2.OutputDirectory, "agent.ini"));
                Check("second build uses a unique folder and skips the zip",
                    !string.Equals(result.OutputDirectory, result2.OutputDirectory, StringComparison.OrdinalIgnoreCase) &&
                    Directory.Exists(result2.OutputDirectory) && string.IsNullOrEmpty(result2.ZipPath));
                Check("empty shared folder falls back to the default",
                    ini2.Get("SharedFolder", "") == @"%USERPROFILE%\RemoteFileManagerShared");

                Check("builder rejects a host with a scheme",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.NormalizeHost("http://192.168.1.5"); }));
                Check("builder rejects a host with spaces",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.NormalizeHost("bad host"); }));
                Check("builder rejects a host with path separators",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.NormalizeHost("..\\evil"); }));
                Check("builder rejects a hostname with a port suffix",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.NormalizeHost("example.com:4545"); }));
                Check("builder accepts an IPv6 literal and a hostname",
                    AgentBuilder.NormalizeHost("2001:db8::1") == "2001:db8::1" &&
                    AgentBuilder.NormalizeHost("agent.example.local") == "agent.example.local");
                Check("builder rejects out-of-range ports",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.NormalizePort(0); }) &&
                    Throws<InvalidOperationException>(delegate { AgentBuilder.NormalizePort(70000); }));
                Check("builder rejects an empty agent template",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.Build(request, new byte[0], token, fingerprint); }));
                Check("builder rejects an invalid certificate fingerprint",
                    Throws<InvalidOperationException>(delegate { AgentBuilder.Build(request, template, token, "not-a-fingerprint"); }));
                Check("builder does not create files outside the root for hostile hosts",
                    !Directory.Exists(Path.Combine(Path.GetTempPath(), "evil")));

                // Saving the chosen listening endpoint must preserve every other setting.
                string configPath = Path.Combine(root, "server-test.ini");
                File.WriteAllLines(configPath, new string[]
                {
                    "# server settings",
                    "ListenAddress=0.0.0.0",
                    "Port=4545",
                    "CertificateFile=server.pfx",
                    "CertificatePassword=secret-password",
                    "Token=" + token
                }, Encoding.UTF8);
                ServerConfig.SaveListenEndpoint(configPath, "127.0.0.1", 30009);
                IniFile saved = IniFile.Load(configPath);
                Check("listen endpoint is saved to server.ini without losing secrets or comments",
                    saved.Get("ListenAddress", "") == "127.0.0.1" && saved.Get("Port", "") == "30009" &&
                    saved.Get("CertificatePassword", "") == "secret-password" &&
                    SecurityUtil.FixedTimeEquals(saved.Get("Token", ""), token) &&
                    File.ReadAllText(configPath, Encoding.UTF8).Contains("# server settings") &&
                    !File.Exists(configPath + ".tmp"));

                // Public IPv4 typed as a listen address is mapped to 0.0.0.0 + Builder host.
                ListenAddressResolution publicResolved = ListenAddressPolicy.Resolve("13.60.79.20");
                Check("public IPv4 becomes a wildcard listener with the public address as Builder host",
                    publicResolved.Action == ListenAddressAction.BindAnyAndMapHost &&
                    publicResolved.BindAddress.Equals(System.Net.IPAddress.Any) &&
                    publicResolved.MappedHost == "13.60.79.20");
                ListenAddressResolution anyResolved = ListenAddressPolicy.Resolve("0.0.0.0");
                ListenAddressResolution loopResolved = ListenAddressPolicy.Resolve("127.0.0.1");
                Check("wildcard and loopback addresses bind directly",
                    anyResolved.Action == ListenAddressAction.BindDirect && anyResolved.BindAddress.Equals(System.Net.IPAddress.Any) &&
                    loopResolved.Action == ListenAddressAction.BindDirect && loopResolved.BindAddress.Equals(System.Net.IPAddress.Loopback));
                Check("reserved and private IPv4 ranges are not treated as public",
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("10.0.0.1")) &&
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("172.16.0.1")) &&
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("192.168.1.1")) &&
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("100.64.0.1")) &&
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("169.254.1.1")) &&
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("192.0.2.10")) &&
                    !ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("224.0.0.1")) &&
                    ListenAddressPolicy.IsPublicIPv4(System.Net.IPAddress.Parse("13.60.79.20")));
                ListenAddressResolution invalidResolved = ListenAddressPolicy.Resolve("192.0.2.10");
                Check("non-local non-public address is rejected with a clear message",
                    invalidResolved.Action == ListenAddressAction.Invalid && invalidResolved.Error.Length > 10);
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        private static void WriteAgentIni(string path, int port, string token, string fingerprint, string shared, string name)
        {
            File.WriteAllLines(path, new string[]
            {
                "Host=127.0.0.1",
                "Port=" + port.ToString(CultureInfo.InvariantCulture),
                "Token=" + token,
                "CertSha256=" + fingerprint,
                "SharedFolder=" + shared,
                "DisplayName=" + name,
                "ReconnectSeconds=1"
            }, Encoding.UTF8);
        }

        private static int GetFreePort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        private static Process StartAgent(string exePath, string workingDirectory)
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = exePath;
            info.WorkingDirectory = workingDirectory;
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            return Process.Start(info);
        }

        private static void StopAgent()
        {
            Process process = _agentProcess;
            _agentProcess = null;
            StopProcess(process);
        }

        private static void StopProcess(Process process)
        {
            if (process == null) return;
            try
            {
                if (!process.HasExited) process.Kill();
                process.WaitForExit(5000);
            }
            catch
            {
                // Already exited.
            }
            try { process.Dispose(); } catch { }
        }

        private static RemoteLocation FindLocation(List<RemoteLocation> locations, string id)
        {
            for (int i = 0; i < locations.Count; i++)
            {
                if (string.Equals(locations[i].Id, id, StringComparison.OrdinalIgnoreCase)) return locations[i];
            }
            return null;
        }

        private static RemoteEntry Find(RemoteListing listing, string name)
        {
            for (int i = 0; i < listing.Entries.Count; i++)
            {
                if (string.Equals(listing.Entries[i].Name, name, StringComparison.OrdinalIgnoreCase)) return listing.Entries[i];
            }
            return null;
        }

        private static bool FilesEqual(string a, string b)
        {
            if (!File.Exists(a) || !File.Exists(b)) return false;
            FileInfo fa = new FileInfo(a);
            FileInfo fb = new FileInfo(b);
            if (fa.Length != fb.Length) return false;
            using (SHA256 sha = SHA256.Create())
            using (FileStream sa = File.OpenRead(a))
            using (FileStream sb = File.OpenRead(b))
            {
                return Convert.ToBase64String(sha.ComputeHash(sa)) == Convert.ToBase64String(sha.ComputeHash(sb));
            }
        }

        private static bool CreateJunction(string junction, string target)
        {
            ProcessStartInfo info = new ProcessStartInfo();
            info.FileName = "cmd.exe";
            info.Arguments = "/c mklink /J \"" + junction + "\" \"" + target + "\"";
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            using (Process p = Process.Start(info))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit(10000);
                if (p.ExitCode != 0)
                {
                    Console.WriteLine("mklink output: " + stdout + " " + stderr);
                    return false;
                }
            }
            return Directory.Exists(junction);
        }

        private static void RemoveJunction(string junction)
        {
            try
            {
                ProcessStartInfo info = new ProcessStartInfo();
                info.FileName = "cmd.exe";
                info.Arguments = "/c rmdir \"" + junction + "\"";
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                using (Process p = Process.Start(info)) { p.WaitForExit(10000); }
            }
            catch
            {
                // Best-effort cleanup.
            }
        }

        private static bool Throws<T>(Action action) where T : Exception
        {
            try
            {
                action();
                return false;
            }
            catch (T)
            {
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void Check(string name, bool condition)
        {
            if (condition)
            {
                _passed++;
                Console.WriteLine("[PASS] " + name);
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + name);
            }
        }
    }
}
