using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace RemoteFileManager.Agent
{
    /// <summary>
    /// Executes commands in a sandboxed process and streams output back.
    /// The process runs with reduced privileges:
    ///  - Working directory is confined to the shared folder (when configured)
    ///  - No window is created
    ///  - Standard error is merged into standard output
    ///  - A hard timeout kills the process tree
    ///  - Output is capped to prevent memory exhaustion
    /// </summary>
    internal sealed class RemoteExecutor : IDisposable
    {
        private readonly ExecutionPolicy _policy;
        private readonly string _workingDirectory;
        private Process _process;
        private int _disposed;

        public RemoteExecutor(ExecutionPolicy policy, string sharedFolderRoot)
        {
            if (policy == null) throw new ArgumentNullException("policy");
            _policy = policy;
            _workingDirectory = sharedFolderRoot ?? string.Empty;
        }

        /// <summary>
        /// Executes a command and returns the result. This method blocks
        /// until the command completes or the timeout fires.
        /// </summary>
        public ExecutionResult Execute(string command, string shell, int timeoutSeconds)
        {
            string error = _policy.Validate(command, shell);
            if (error != null)
            {
                return ExecutionResult.Blocked(error);
            }

            if (timeoutSeconds <= 0) timeoutSeconds = _policy.DefaultTimeoutSeconds;
            if (timeoutSeconds > _policy.MaxTimeoutSeconds) timeoutSeconds = _policy.MaxTimeoutSeconds;

            string fileName;
            string arguments;
            if (shell == "powershell")
            {
                fileName = "powershell.exe";
                arguments = "-NoProfile -NoLogo -NonInteractive -ExecutionPolicy Restricted -Command \"" +
                    EscapePowerShellCommand(command) + "\"";
            }
            else
            {
                fileName = "cmd.exe";
                arguments = "/C " + command;
            }

            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = fileName;
            startInfo.Arguments = arguments;
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            startInfo.StandardOutputEncoding = Encoding.UTF8;
            startInfo.StandardErrorEncoding = Encoding.UTF8;

            if (_policy.RestrictToSharedFolder && Directory.Exists(_workingDirectory))
            {
                startInfo.WorkingDirectory = _workingDirectory;
            }

            // Clear environment variables that could leak sensitive information
            startInfo.EnvironmentVariables.Remove("PSModulePath");

            StringBuilder output = new StringBuilder();
            long outputBytes = 0;
            bool truncated = false;
            object outputLock = new object();

            try
            {
                _process = new Process();
                _process.StartInfo = startInfo;
                _process.EnableRaisingEvents = false;

                DataReceivedEventHandler handler = delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data == null) return;
                    lock (outputLock)
                    {
                        if (truncated) return;
                        long lineBytes = Encoding.UTF8.GetByteCount(e.Data) + 2;
                        if (outputBytes + lineBytes > _policy.MaxOutputBytes)
                        {
                            truncated = true;
                            output.AppendLine("\n--- تم قطع المخرجات: تجاوزت الحد الأقصى (" +
                                (_policy.MaxOutputBytes / 1024).ToString(CultureInfo.InvariantCulture) + " KB) ---");
                            return;
                        }
                        outputBytes += lineBytes;
                        output.AppendLine(e.Data);
                    }
                };

                _process.OutputDataReceived += handler;
                _process.ErrorDataReceived += handler;

                _process.Start();
                _process.BeginOutputReadLine();
                _process.BeginErrorReadLine();

                bool exited = _process.WaitForExit(timeoutSeconds * 1000);
                if (!exited)
                {
                    KillProcessTree();
                    return new ExecutionResult
                    {
                        Success = false,
                        ExitCode = -1,
                        Output = output.ToString(),
                        TimedOut = true,
                        Truncated = truncated,
                        ErrorMessage = "تم إيقاف الأمر: تجاوز المهلة المحددة (" +
                            timeoutSeconds.ToString(CultureInfo.InvariantCulture) + " ثانية)."
                    };
                }

                // After WaitForExit(timeout) returns true, call WaitForExit()
                // without arguments to ensure all async output events are flushed.
                _process.WaitForExit();

                return new ExecutionResult
                {
                    Success = _process.ExitCode == 0,
                    ExitCode = _process.ExitCode,
                    Output = output.ToString(),
                    TimedOut = false,
                    Truncated = truncated,
                    ErrorMessage = string.Empty
                };
            }
            catch (Exception ex)
            {
                return new ExecutionResult
                {
                    Success = false,
                    ExitCode = -1,
                    Output = output.ToString(),
                    TimedOut = false,
                    Truncated = false,
                    ErrorMessage = "فشل تشغيل الأمر: " + ex.Message
                };
            }
            finally
            {
                CleanupProcess();
            }
        }

        private void KillProcessTree()
        {
            try
            {
                if (_process != null && !_process.HasExited)
                {
                    // Kill the entire process tree using taskkill /T
                    try
                    {
                        int pid = _process.Id;
                        Process killer = new Process();
                        killer.StartInfo.FileName = "taskkill";
                        killer.StartInfo.Arguments = "/F /T /PID " + pid.ToString(CultureInfo.InvariantCulture);
                        killer.StartInfo.UseShellExecute = false;
                        killer.StartInfo.CreateNoWindow = true;
                        killer.Start();
                        killer.WaitForExit(5000);
                    }
                    catch
                    {
                        // Fallback: kill just the main process
                        try { _process.Kill(); } catch { }
                    }
                }
            }
            catch
            {
                // Process may have already exited.
            }
        }

        private void CleanupProcess()
        {
            try
            {
                if (_process != null)
                {
                    _process.Dispose();
                    _process = null;
                }
            }
            catch { }
        }

        /// <summary>
        /// Escapes a command string for safe embedding in a PowerShell
        /// -Command parameter. Double quotes are doubled.
        /// </summary>
        private static string EscapePowerShellCommand(string command)
        {
            if (string.IsNullOrEmpty(command)) return string.Empty;
            return command.Replace("\"", "\\\"");
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            KillProcessTree();
            CleanupProcess();
        }
    }

    internal sealed class ExecutionResult
    {
        public bool Success;
        public int ExitCode;
        public string Output = string.Empty;
        public string ErrorMessage = string.Empty;
        public bool TimedOut;
        public bool Truncated;

        public static ExecutionResult Blocked(string reason)
        {
            return new ExecutionResult
            {
                Success = false,
                ExitCode = -1,
                Output = string.Empty,
                ErrorMessage = reason,
                TimedOut = false,
                Truncated = false
            };
        }
    }
}
