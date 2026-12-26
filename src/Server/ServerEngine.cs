using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;

namespace RemoteFileManager.Server
{
    internal sealed class ServerEngine : IDisposable
    {
        private readonly ServerConfig _config;
        private readonly X509Certificate2 _certificate;
        private readonly string _certificateFingerprint;
        private readonly SemaphoreSlim _handshakeSlots = new SemaphoreSlim(64, 64);
        private const int MaxConnectedClients = 200;
        private readonly object _sessionsLock = new object();
        private readonly object _listenerLock = new object();
        private readonly List<ClientSession> _sessions = new List<ClientSession>();
        private TcpListener _listener;
        private Thread _acceptThread;
        private volatile bool _stopping;
        private int _disposed;

        public IPAddress Address { get; private set; }
        public int Port { get; private set; }
        public string Token { get { return _config.Token; } }
        public string CertificateFingerprint { get { return _certificateFingerprint; } }

        public event Action<ClientSession> ClientConnected;
        public event Action<ClientSession> ClientDisconnected;

        /// <summary>Returns a snapshot of all currently connected sessions.</summary>
        public ClientSession[] GetConnectedSessions()
        {
            lock (_sessionsLock)
            {
                return _sessions.ToArray();
            }
        }

        public ServerEngine(ServerConfig config)
        {
            if (config == null) throw new ArgumentNullException("config");
            _config = config;

            IPAddress address;
            if (!IPAddress.TryParse(config.ListenAddress, out address))
            {
                throw new InvalidDataException("ListenAddress must be an IP address, for example 0.0.0.0 or 127.0.0.1.");
            }
            Address = address;
            Port = config.Port;
            _certificate = config.LoadCertificate();
            _certificateFingerprint = SecurityUtil.Sha256Hex(_certificate.RawData).ToUpperInvariant();
        }

        public void Start()
        {
            lock (_listenerLock)
            {
                if (_stopping) throw new ObjectDisposedException("ServerEngine");
                StartListenerLocked(Address, Port);
                ServerLog.Write("Server listening on " + Address + ":" + Port);
            }
        }

        /// <summary>
        /// Switches the listening endpoint at runtime. Current agent sessions are
        /// closed and the old port stops accepting. If the new endpoint cannot be
        /// bound, the previous one is restored when possible.
        /// </summary>
        public void Restart(string listenAddress, int port)
        {
            IPAddress address;
            if (!IPAddress.TryParse(listenAddress ?? string.Empty, out address))
            {
                throw new InvalidDataException("عنوان الاستماع يجب أن يكون عنوان IP صالحًا مثل 0.0.0.0 أو 127.0.0.1.");
            }
            if (port < 1 || port > 65535)
            {
                throw new InvalidDataException("المنفذ يجب أن يكون رقمًا بين 1 و 65535.");
            }

            lock (_listenerLock)
            {
                if (_stopping) throw new ObjectDisposedException("ServerEngine");
                IPAddress oldAddress = Address;
                int oldPort = Port;
                TcpListener oldListener = _listener;
                _listener = null;
                try { if (oldListener != null) oldListener.Stop(); } catch { }

                CloseAllSessions("Server is changing its listening endpoint");

                try
                {
                    StartListenerLocked(address, port);
                }
                catch
                {
                    try
                    {
                        StartListenerLocked(oldAddress, oldPort);
                        ServerLog.Write("Listener change failed; restored " + oldAddress + ":" + oldPort);
                    }
                    catch (Exception rollbackError)
                    {
                        ServerLog.Write("Listener change failed and rollback failed: " + rollbackError.Message);
                    }
                    throw;
                }

                _config.ListenAddress = address.ToString();
                _config.Port = port;
                ServerLog.Write("Server listening on " + address + ":" + port + " (listener restarted)");
            }
        }

        public void PersistListenEndpoint()
        {
            lock (_listenerLock)
            {
                ServerConfig.SaveListenEndpoint(_config.ConfigPath, Address.ToString(), Port);
            }
        }

        private void StartListenerLocked(IPAddress address, int port)
        {
            TcpListener listener = new TcpListener(address, port);
            listener.Server.NoDelay = true;
            listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            listener.Start(256);
            _listener = listener;
            Address = address;
            Port = port;
            Thread thread = new Thread(AcceptLoop);
            thread.IsBackground = true;
            thread.Name = "RFM-Accept";
            thread.Start(listener);
            _acceptThread = thread;
        }

        private void CloseAllSessions(string reason)
        {
            ClientSession[] snapshot;
            lock (_sessionsLock)
            {
                snapshot = _sessions.ToArray();
            }
            for (int i = 0; i < snapshot.Length; i++)
            {
                try { snapshot[i].Close(reason); } catch { }
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _stopping = true;
            try { if (_listener != null) _listener.Stop(); } catch { }

            ClientSession[] snapshot;
            lock (_sessionsLock)
            {
                snapshot = _sessions.ToArray();
            }
            for (int i = 0; i < snapshot.Length; i++)
            {
                try { snapshot[i].Close("Server shutting down"); } catch { }
            }

            try { _certificate.Dispose(); } catch { }
            try { _handshakeSlots.Dispose(); } catch { }
            ServerLog.Write("Server stopped.");
        }

        private int ConnectedCount
        {
            get { lock (_sessionsLock) { return _sessions.Count; } }
        }

        private void AcceptLoop(object state)
        {
            TcpListener listener = (TcpListener)state;
            while (!_stopping && ReferenceEquals(listener, _listener))
            {
                TcpClient tcp = null;
                try
                {
                    tcp = listener.AcceptTcpClient();
                }
                catch (SocketException ex)
                {
                    if (_stopping || !ReferenceEquals(listener, _listener)) break;
                    ServerLog.Write("Accept error: " + ex.Message);
                    Thread.Sleep(50);
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (InvalidOperationException)
                {
                    break;
                }

                // Reject if we have too many connected clients
                if (ConnectedCount >= MaxConnectedClients)
                {
                    ServerLog.Write("Max clients reached (" + MaxConnectedClients + "); rejecting " + SafeEndpoint(tcp));
                    try { tcp.Close(); } catch { }
                    continue;
                }

                if (!_handshakeSlots.Wait(0))
                {
                    ServerLog.Write("Too many pending handshakes; rejecting " + SafeEndpoint(tcp));
                    try { tcp.Close(); } catch { }
                    continue;
                }
                ThreadPool.QueueUserWorkItem(HandleIncoming, tcp);
            }
        }

        private void HandleIncoming(object state)
        {
            TcpClient tcp = (TcpClient)state;
            bool transferred = false;
            string endpoint = SafeEndpoint(tcp);
            try
            {
                tcp.NoDelay = true;
                tcp.ReceiveBufferSize = 128 * 1024;
                tcp.SendBufferSize = 128 * 1024;
                tcp.ReceiveTimeout = 15000;
                tcp.SendTimeout = 15000;
                // Enable TCP keep-alive to detect dead connections faster
                tcp.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.KeepAlive, true);
                NetworkStream network = tcp.GetStream();
                network.ReadTimeout = 15000;
                network.WriteTimeout = 15000;

                SslStream ssl = new SslStream(network, false);
                ssl.ReadTimeout = 15000;
                ssl.WriteTimeout = 15000;

                try
                {
                    ssl.AuthenticateAsServer(_certificate, false, ProtocolConstants.TlsProtocol, false);
                }
                catch (Exception ex)
                {
                    if (!_stopping) ServerLog.Write("TLS handshake failed from " + endpoint + ": " + ex.Message);
                    return;
                }

                Frame auth = FrameCodec.ReadFrame(ssl);
                if (auth == null) return;
                if (auth.Kind != ProtocolConstants.KindRequest || auth.Command != "auth" || auth.Args.Length != 2)
                {
                    ServerLog.Write("Invalid authentication request from " + endpoint);
                    return;
                }

                if (!SecurityUtil.FixedTimeEquals(auth.Args[0], _config.Token))
                {
                    ServerLog.Write("Authentication failed from " + endpoint);
                    try { FrameCodec.WriteFrame(ssl, Frame.Response(auth.Id, false, "Authentication failed.")); } catch { }
                    return;
                }

                string displayName = SanitizeDisplayName(auth.Args[1]);
                ssl.ReadTimeout = 60000;
                ssl.WriteTimeout = 60000;
                tcp.ReceiveTimeout = 60000;
                tcp.SendTimeout = 60000;
                FrameCodec.WriteFrame(ssl, Frame.Response(auth.Id, true, string.Empty));

                ClientSession session = new ClientSession(tcp, ssl, endpoint, displayName);
                session.Closed += OnSessionClosed;
                lock (_sessionsLock)
                {
                    _sessions.Add(session);
                }
                transferred = true;

                ServerLog.Write("Agent connected: " + session + " (TLS " + ssl.SslProtocol + ")");
                Action<ClientSession> handler = ClientConnected;
                if (handler != null)
                {
                    try { handler(session); } catch { }
                }
            }
            catch (Exception ex)
            {
                if (!_stopping) ServerLog.Write("Connection setup error from " + endpoint + ": " + ex.Message);
            }
            finally
            {
                if (!transferred)
                {
                    try { tcp.Close(); } catch { }
                }
                try { _handshakeSlots.Release(); } catch (ObjectDisposedException) { }
            }
        }

        private void OnSessionClosed(ClientSession session, string reason)
        {
            lock (_sessionsLock)
            {
                _sessions.Remove(session);
            }
            if (!_stopping) ServerLog.Write("Agent disconnected: " + session + " (" + reason + ")");

            Action<ClientSession> handler = ClientDisconnected;
            if (handler != null)
            {
                try { handler(session); } catch { }
            }
        }

        private static string SafeEndpoint(TcpClient tcp)
        {
            try
            {
                if (tcp != null && tcp.Client != null && tcp.Client.RemoteEndPoint != null)
                {
                    return tcp.Client.RemoteEndPoint.ToString();
                }
            }
            catch
            {
                // Fall through to the generic label.
            }
            return "unknown endpoint";
        }

        private static string SanitizeDisplayName(string name)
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
