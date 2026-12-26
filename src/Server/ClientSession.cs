using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading;

namespace RemoteFileManager.Server
{
    /// <summary>
    /// Represents one authenticated agent connection. Requests are serialized per
    /// connection because the protocol is strictly request/response on each stream.
    /// </summary>
    internal sealed class ClientSession : IDisposable
    {
        private readonly TcpClient _tcp;
        private readonly SslStream _ssl;
        private readonly object _ioLock = new object();
        private readonly string _endPoint;
        private readonly string _displayName;
        private long _nextId;
        private int _closed;

        public event Action<ClientSession, string> Closed;

        public string DisplayName { get { return _displayName; } }
        public string EndPoint { get { return _endPoint; } }
        public bool IsClosed { get { return Thread.VolatileRead(ref _closed) != 0; } }

        public ClientSession(TcpClient tcp, SslStream ssl, string endPoint, string displayName)
        {
            _tcp = tcp;
            _ssl = ssl;
            _endPoint = endPoint;
            _displayName = displayName;
        }

        public override string ToString()
        {
            return _displayName + "  [" + _endPoint + "]";
        }

        public void Close(string reason)
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            try { _ssl.Close(); } catch { }
            try { _tcp.Close(); } catch { }
            Action<ClientSession, string> handler = Closed;
            if (handler != null)
            {
                try { handler(this, reason ?? "Connection closed"); } catch { }
            }
        }

        public void Dispose()
        {
            Close("Disposed");
        }

        public bool Ping()
        {
            if (IsClosed) return false;
            // If a transfer is in progress, do not wait: the active operation detects failures.
            // Try for up to 5 seconds to avoid pile-up when many sessions are pinged.
            if (!Monitor.TryEnter(_ioLock, 5000)) return true;
            try
            {
                if (IsClosed) return false;
                long id = NextId();
                try
                {
                    FrameCodec.WriteFrame(_ssl, Frame.Request(id, "ping"));
                    Frame response = ReadResponse(id);
                    if (!response.Ok) throw new RemoteException(string.IsNullOrEmpty(response.Error) ? "Keep-alive failed." : response.Error);
                    return true;
                }
                catch (Exception ex)
                {
                    Close("Keep-alive failed: " + ex.Message);
                    return false;
                }
            }
            finally
            {
                Monitor.Exit(_ioLock);
            }
        }

        public RemoteListing List(string relativePath)
        {
            return List("shared", relativePath);
        }

        public RemoteListing List(string locationId, string relativePath)
        {
            string[] args = Execute("list", new string[] { locationId ?? "shared", relativePath ?? string.Empty });
            try
            {
                return ParseListing(args);
            }
            catch (Exception ex)
            {
                Close("Invalid folder listing response: " + ex.Message);
                throw new IOException("The agent sent an invalid folder listing.", ex);
            }
        }

        public List<RemoteLocation> GetLocations()
        {
            string[] args = Execute("locations", new string[0]);
            try
            {
                return ParseLocations(args);
            }
            catch (Exception ex)
            {
                Close("Invalid quick locations response: " + ex.Message);
                throw new IOException("The agent sent an invalid quick locations list.", ex);
            }
        }

        public void MakeDirectory(string relativePath)
        {
            MakeDirectory("shared", relativePath);
        }

        public void MakeDirectory(string locationId, string relativePath)
        {
            Execute("mkdir", new string[] { locationId ?? "shared", relativePath ?? string.Empty });
        }

        public void Rename(string relativePath, string newName)
        {
            Rename("shared", relativePath, newName);
        }

        public void Rename(string locationId, string relativePath, string newName)
        {
            Execute("rename", new string[] { locationId ?? "shared", relativePath ?? string.Empty, newName ?? string.Empty });
        }

        public void Delete(string relativePath, bool recursive)
        {
            Delete("shared", relativePath, recursive);
        }

        public void Delete(string locationId, string relativePath, bool recursive)
        {
            Execute("delete", new string[] { locationId ?? "shared", relativePath ?? string.Empty, recursive ? "1" : "0" });
        }

        public void Download(string relativePath, string localPath, Action<long, long> progress)
        {
            Download("shared", relativePath, localPath, progress);
        }

        public void Download(string locationId, string relativePath, string localPath, Action<long, long> progress)
        {
            if (string.IsNullOrEmpty(localPath)) throw new ArgumentException("A local destination path is required.", "localPath");
            string fullLocal = Path.GetFullPath(localPath);
            string localDirectory = Path.GetDirectoryName(fullLocal);
            if (string.IsNullOrEmpty(localDirectory) || !Directory.Exists(localDirectory))
            {
                throw new IOException("The local destination folder does not exist.");
            }
            if (Directory.Exists(fullLocal))
            {
                throw new IOException("The local destination path is a folder.");
            }
            if (IsClosed) throw new IOException("The agent is not connected.");

            if (!Monitor.TryEnter(_ioLock, 90000))
                throw new IOException("The agent is busy with another operation.");
            try
            {
                if (IsClosed) throw new IOException("The agent is not connected.");
                long id = NextId();
                Frame response;
                try
                {
                    FrameCodec.WriteFrame(_ssl, Frame.Request(id, "download", locationId ?? "shared", relativePath ?? string.Empty));
                    response = ReadResponse(id);
                }
                catch (Exception ex)
                {
                    Close("Connection error: " + ex.Message);
                    throw new IOException("Connection to the agent was lost: " + ex.Message, ex);
                }

                if (!response.Ok)
                {
                    throw new RemoteException(string.IsNullOrEmpty(response.Error) ? "The agent could not open the file." : response.Error);
                }

                long expected;
                if (response.Args.Length != 1 ||
                    !long.TryParse(response.Args[0], NumberStyles.None, CultureInfo.InvariantCulture, out expected) ||
                    expected < 0)
                {
                    Close("Invalid download response.");
                    throw new IOException("The agent sent an invalid download response.");
                }

                string fileName = Path.GetFileName(fullLocal);
                string tempPath = Path.Combine(localDirectory,
                    "." + fileName + "." + Guid.NewGuid().ToString("N") + ".part");
                FileStream output = null;
                bool moved = false;
                try
                {
                    output = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                        ProtocolConstants.ChunkSize, FileOptions.SequentialScan);
                    long total = 0;
                    SafeProgress(progress, 0, expected);

                    while (true)
                    {
                        Frame frame = FrameCodec.ReadFrame(_ssl);
                        if (frame == null) throw new EndOfStreamException("The agent closed the connection during download.");
                        if (frame.Id != id) throw new InvalidDataException("Download frame ID mismatch.");
                        if (frame.Kind == ProtocolConstants.KindChunk)
                        {
                            total += frame.Count;
                            if (total > expected) throw new InvalidDataException("The agent sent more data than declared.");
                            output.Write(frame.Data, 0, frame.Count);
                            SafeProgress(progress, total, expected);
                        }
                        else if (frame.Kind == ProtocolConstants.KindEnd)
                        {
                            break;
                        }
                        else
                        {
                            throw new InvalidDataException("Unexpected frame during download.");
                        }
                    }

                    if (total != expected) throw new InvalidDataException("Downloaded size does not match the declared size.");
                    output.Flush(true);
                    output.Dispose();
                    output = null;

                    if (File.Exists(fullLocal)) File.Replace(tempPath, fullLocal, null, true);
                    else File.Move(tempPath, fullLocal);
                    moved = true;
                    SafeProgress(progress, expected, expected);
                }
                catch (Exception ex)
                {
                    Close("Download failed: " + ex.Message);
                    throw new IOException("Download failed: " + ex.Message, ex);
                }
                finally
                {
                    if (output != null)
                    {
                        try { output.Dispose(); } catch { }
                    }
                    if (!moved)
                    {
                        try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                    }
                }
            }
            finally
            {
                Monitor.Exit(_ioLock);
            }
        }

        public void Upload(string localPath, string remoteRelativePath, Action<long, long> progress)
        {
            Upload(localPath, "shared", remoteRelativePath, progress);
        }

        public void Upload(string localPath, string locationId, string remoteRelativePath, Action<long, long> progress)
        {
            if (string.IsNullOrEmpty(localPath)) throw new ArgumentException("A local source path is required.", "localPath");
            string fullLocal = Path.GetFullPath(localPath);
            if (IsClosed) throw new IOException("The agent is not connected.");

            using (FileStream input = new FileStream(fullLocal, FileMode.Open, FileAccess.Read, FileShare.Read,
                ProtocolConstants.ChunkSize, FileOptions.SequentialScan))
            {
                long length = input.Length;
                if (!Monitor.TryEnter(_ioLock, 90000))
                    throw new IOException("The agent is busy with another operation.");
                try
                {
                    if (IsClosed) throw new IOException("The agent is not connected.");
                    long id = NextId();
                    Frame response;
                    try
                    {
                        FrameCodec.WriteFrame(_ssl, Frame.Request(id, "upload_start", locationId ?? "shared",
                            remoteRelativePath ?? string.Empty, length.ToString(CultureInfo.InvariantCulture)));
                        response = ReadResponse(id);
                    }
                    catch (Exception ex)
                    {
                        Close("Connection error: " + ex.Message);
                        throw new IOException("Connection to the agent was lost: " + ex.Message, ex);
                    }

                    if (!response.Ok)
                    {
                        throw new RemoteException(string.IsNullOrEmpty(response.Error) ? "The agent refused the upload." : response.Error);
                    }

                    try
                    {
                        SafeProgress(progress, 0, length);
                        byte[] buffer = new byte[ProtocolConstants.ChunkSize];
                        long sent = 0;
                        while (sent < length)
                        {
                            int wanted = (int)Math.Min((long)buffer.Length, length - sent);
                            int read = input.Read(buffer, 0, wanted);
                            if (read <= 0) throw new EndOfStreamException("The local file changed or was truncated during upload.");
                            FrameCodec.WriteFrame(_ssl, Frame.Chunk(id, buffer, 0, read));
                            sent += read;
                            SafeProgress(progress, sent, length);
                        }
                        FrameCodec.WriteFrame(_ssl, Frame.End(id));
                        response = ReadResponse(id);
                        if (!response.Ok)
                        {
                            throw new RemoteException(string.IsNullOrEmpty(response.Error) ? "The agent could not finish the upload." : response.Error);
                        }
                        SafeProgress(progress, length, length);
                    }
                    catch (RemoteException)
                    {
                        throw;
                    }
                    catch (Exception ex)
                    {
                        Close("Upload failed: " + ex.Message);
                        throw new IOException("Upload failed: " + ex.Message, ex);
                    }
                }
                finally
                {
                    Monitor.Exit(_ioLock);
                }
            }
        }

        /// <summary>
        /// Reads up to maxBytes of a remote file into memory for a read-only preview.
        /// No temporary file is created and nothing is executed or opened externally.
        /// </summary>
        public RemotePreview Preview(string relativePath, int maxBytes)
        {
            return Preview("shared", relativePath, maxBytes);
        }

        public RemotePreview Preview(string locationId, string relativePath, int maxBytes)
        {
            if (maxBytes <= 0 || maxBytes > ProtocolConstants.PreviewMaxRequestBytes)
            {
                throw new ArgumentOutOfRangeException("maxBytes");
            }
            if (IsClosed) throw new IOException("The agent is not connected.");
            if (!Monitor.TryEnter(_ioLock, 90000))
            {
                throw new IOException("The agent is busy with another operation (timed out waiting for lock).");
            }
            try
            {
                if (IsClosed) throw new IOException("The agent is not connected.");
                long id = NextId();
                Frame response;
                try
                {
                    FrameCodec.WriteFrame(_ssl, Frame.Request(id, "preview", locationId ?? "shared",
                        relativePath ?? string.Empty, maxBytes.ToString(CultureInfo.InvariantCulture)));
                    response = ReadResponse(id);
                }
                catch (Exception ex)
                {
                    Close("Connection error: " + ex.Message);
                    throw new IOException("Connection to the agent was lost: " + ex.Message, ex);
                }

                if (!response.Ok)
                {
                    throw new RemoteException(string.IsNullOrEmpty(response.Error) ? "The agent could not open the file." : response.Error);
                }

                long expected;
                long totalSize;
                if (response.Args.Length != 3 ||
                    !long.TryParse(response.Args[0], NumberStyles.None, CultureInfo.InvariantCulture, out expected) ||
                    (response.Args[1] != "0" && response.Args[1] != "1") ||
                    !long.TryParse(response.Args[2], NumberStyles.None, CultureInfo.InvariantCulture, out totalSize) ||
                    expected < 0 || expected > maxBytes || totalSize < expected)
                {
                    Close("Invalid preview response.");
                    throw new IOException("The agent sent an invalid preview response.");
                }

                bool truncated = response.Args[1] == "1";
                MemoryStream data = new MemoryStream((int)expected);
                try
                {
                    long total = 0;
                    while (true)
                    {
                        Frame frame = FrameCodec.ReadFrame(_ssl);
                        if (frame == null) throw new EndOfStreamException("The agent closed the connection during preview.");
                        if (frame.Id != id) throw new InvalidDataException("Preview frame ID mismatch.");
                        if (frame.Kind == ProtocolConstants.KindChunk)
                        {
                            total += frame.Count;
                            if (total > expected) throw new InvalidDataException("The agent sent more preview data than declared.");
                            data.Write(frame.Data, 0, frame.Count);
                        }
                        else if (frame.Kind == ProtocolConstants.KindEnd)
                        {
                            break;
                        }
                        else
                        {
                            throw new InvalidDataException("Unexpected frame during preview.");
                        }
                    }
                    if (total != expected) throw new InvalidDataException("Previewed size does not match the declared size.");
                }
                catch (Exception ex)
                {
                    data.Dispose();
                    Close("Preview failed: " + ex.Message);
                    throw new IOException("Preview failed: " + ex.Message, ex);
                }

                RemotePreview preview = new RemotePreview();
                preview.Data = data.ToArray();
                preview.TotalSize = totalSize;
                preview.Truncated = truncated;
                data.Dispose();
                return preview;
            }
            finally
            {
                Monitor.Exit(_ioLock);
            }
        }

        /// <summary>
        /// Queries whether the agent supports remote execution and which shells.
        /// Returns args: [enabled, powershell, cmd, maxTimeout, defaultTimeout]
        /// </summary>
        public string[] GetExecCapability()
        {
            return Execute("exec_capability", new string[0]);
        }

        /// <summary>
        /// Executes a command on the remote agent.
        /// Returns args: [exitCode, timedOut, truncated, output]
        /// </summary>
        public string[] RemoteExec(string shell, string command, int timeoutSeconds)
        {
            if (string.IsNullOrEmpty(command)) throw new ArgumentException("Command is required.", "command");
            string[] args = timeoutSeconds > 0
                ? new string[] { shell ?? "powershell", command, timeoutSeconds.ToString(CultureInfo.InvariantCulture) }
                : new string[] { shell ?? "powershell", command };
            return Execute("exec", args);
        }

        private static void SafeProgress(Action<long, long> progress, long done, long total)
        {
            if (progress == null) return;
            try { progress(done, total); } catch { }
        }

        private string[] Execute(string command, string[] args)
        {
            if (IsClosed) throw new IOException("The agent is not connected.");
            // Use TryEnter with timeout so the caller is never blocked forever
            bool acquired = Monitor.TryEnter(_ioLock, 90000); // 90 seconds max wait
            if (!acquired)
            {
                throw new IOException("The agent is busy with another operation (timed out waiting for lock).");
            }
            try
            {
                if (IsClosed) throw new IOException("The agent is not connected.");
                long id = NextId();
                Frame response;
                try
                {
                    FrameCodec.WriteFrame(_ssl, Frame.Request(id, command, args));
                    response = ReadResponse(id);
                }
                catch (Exception ex)
                {
                    Close("Connection error: " + ex.Message);
                    throw new IOException("Connection to the agent was lost: " + ex.Message, ex);
                }

                if (!response.Ok)
                {
                    throw new RemoteException(string.IsNullOrEmpty(response.Error) ? "The operation failed." : response.Error);
                }
                return response.Args ?? new string[0];
            }
            finally
            {
                Monitor.Exit(_ioLock);
            }
        }

        private Frame ReadResponse(long expectedId)
        {
            Frame frame;
            try
            {
                frame = FrameCodec.ReadFrame(_ssl);
            }
            catch (IOException ex)
            {
                // Wrap timeout / connection-reset so callers see a clean message
                throw new IOException("Agent did not respond in time or connection was reset: " + ex.Message, ex);
            }
            if (frame == null) throw new EndOfStreamException("The agent closed the connection.");
            if (frame.Kind != ProtocolConstants.KindResponse) throw new InvalidDataException("Expected a response frame.");
            if (frame.Id != expectedId) throw new InvalidDataException("Response ID mismatch.");
            return frame;
        }

        private long NextId()
        {
            return Interlocked.Increment(ref _nextId);
        }

        private static List<RemoteLocation> ParseLocations(string[] args)
        {
            if (args.Length < 1) throw new InvalidDataException("Missing locations header.");
            int count;
            if (!int.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out count) ||
                count < 0 || count > 64 || args.Length != 1 + count * 2)
            {
                throw new InvalidDataException("Invalid locations list.");
            }
            List<RemoteLocation> list = new List<RemoteLocation>(count);
            for (int i = 0; i < count; i++)
            {
                string id = args[1 + i * 2];
                string path = args[2 + i * 2];
                if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(path))
                {
                    throw new InvalidDataException("Invalid location entry.");
                }
                list.Add(new RemoteLocation(id, path));
            }
            return list;
        }

        private static RemoteListing ParseListing(string[] args)
        {
            if (args.Length < 2) throw new InvalidDataException("Missing listing header.");
            if (args[0] != "0" && args[0] != "1") throw new InvalidDataException("Invalid truncation flag.");

            int count;
            if (!int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out count) ||
                count < 0 || count > ProtocolConstants.MaxListEntries)
            {
                throw new InvalidDataException("Invalid entry count.");
            }
            if (args.Length != 2 + count * 4) throw new InvalidDataException("Entry count does not match the payload.");

            RemoteListing listing = new RemoteListing();
            listing.Truncated = args[0] == "1";
            for (int i = 0; i < count; i++)
            {
                int p = 2 + i * 4;
                string name = args[p];
                if (string.IsNullOrEmpty(name)) throw new InvalidDataException("Empty entry name.");
                if (args[p + 1] != "0" && args[p + 1] != "1") throw new InvalidDataException("Invalid entry type.");

                long size;
                long ticks;
                if (!long.TryParse(args[p + 2], NumberStyles.None, CultureInfo.InvariantCulture, out size) || size < 0)
                {
                    throw new InvalidDataException("Invalid entry size.");
                }
                if (!long.TryParse(args[p + 3], NumberStyles.None, CultureInfo.InvariantCulture, out ticks) ||
                    ticks < 0 || ticks > DateTime.MaxValue.Ticks)
                {
                    throw new InvalidDataException("Invalid entry timestamp.");
                }

                RemoteEntry entry = new RemoteEntry();
                entry.Name = name;
                entry.IsDirectory = args[p + 1] == "1";
                entry.Size = size;
                entry.LastWriteUtcTicks = ticks;
                listing.Entries.Add(entry);
            }
            return listing;
        }
    }
}
