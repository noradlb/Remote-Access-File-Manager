using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Security;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace RemoteFileManager
{
    internal static class ProtocolConstants
    {
        public const int DefaultPort = 4545;
        public const int MaxFrameBytes = 32 * 1024 * 1024;
        public const int MaxChunkBytes = 1024 * 1024;
        public const int ChunkSize = 64 * 1024;
        public const int MaxStringBytes = 1024 * 1024;
        public const int MaxArgs = 250000;
        public const int MaxListEntries = 20000;

        public const byte KindRequest = 1;
        public const byte KindResponse = 2;
        public const byte KindChunk = 3;
        public const byte KindEnd = 4;

        public const int ExecMaxCommandLength = 8192;
        public const int ExecMaxOutputBytes = 8 * 1024 * 1024;
        public const int ExecMaxTimeoutSeconds = 600;
        public const int ExecDefaultTimeoutSeconds = 30;

        // Safe preview limits. Preview requests are read-only and bounded on the agent.
        public const int PreviewMaxTextBytes = 512 * 1024;
        public const int PreviewMaxImageBytes = 16 * 1024 * 1024;
        public const int PreviewMaxPdfBytes = 32 * 1024 * 1024;
        public const int PreviewMaxRequestBytes = 32 * 1024 * 1024;

        public static readonly SslProtocols TlsProtocol = SslProtocols.Tls12;
    }

    internal sealed class RemoteException : Exception
    {
        public RemoteException(string message) : base(message) { }
    }

    internal sealed class RemoteEntry
    {
        public string Name = string.Empty;
        public bool IsDirectory;
        public long Size;
        public long LastWriteUtcTicks;
    }

    internal sealed class RemoteListing
    {
        public List<RemoteEntry> Entries = new List<RemoteEntry>();
        public bool Truncated;
    }

    internal sealed class RemoteLocation
    {
        public string Id = string.Empty;
        public string Path = string.Empty;

        public RemoteLocation() { }

        public RemoteLocation(string id, string path)
        {
            Id = id ?? string.Empty;
            Path = path ?? string.Empty;
        }
    }

    internal sealed class RemotePreview
    {
        public byte[] Data = new byte[0];
        public long TotalSize = 0;
        public bool Truncated = false;
    }

    internal sealed class TransferProgress
    {
        public string FileName = string.Empty;
        public long Done;
        public long Total;
        public int Index;
        public int Count;

        public TransferProgress(string fileName, long done, long total, int index, int count)
        {
            FileName = fileName;
            Done = done;
            Total = total;
            Index = index;
            Count = count;
        }
    }

    /// <summary>
    /// One protocol frame. Frames are length-prefixed and carry a request, a response,
    /// a file chunk, or an end-of-file marker.
    /// </summary>
    internal sealed class Frame
    {
        public byte Kind;
        public long Id;
        public string Command = string.Empty;
        public string[] Args = new string[0];
        public bool Ok;
        public string Error = string.Empty;
        public byte[] Data = new byte[0];
        public int Offset;
        public int Count;

        public static Frame Request(long id, string command, params string[] args)
        {
            Frame frame = new Frame();
            frame.Kind = ProtocolConstants.KindRequest;
            frame.Id = id;
            frame.Command = command ?? string.Empty;
            frame.Args = args ?? new string[0];
            return frame;
        }

        public static Frame Response(long id, bool ok, string error, params string[] args)
        {
            Frame frame = new Frame();
            frame.Kind = ProtocolConstants.KindResponse;
            frame.Id = id;
            frame.Ok = ok;
            frame.Error = error ?? string.Empty;
            frame.Args = args ?? new string[0];
            return frame;
        }

        public static Frame Chunk(long id, byte[] data, int offset, int count)
        {
            Frame frame = new Frame();
            frame.Kind = ProtocolConstants.KindChunk;
            frame.Id = id;
            frame.Data = data;
            frame.Offset = offset;
            frame.Count = count;
            return frame;
        }

        public static Frame End(long id)
        {
            Frame frame = new Frame();
            frame.Kind = ProtocolConstants.KindEnd;
            frame.Id = id;
            return frame;
        }
    }

    /// <summary>
    /// Binary framing for the TLS stream. Every frame is: [int32 body length][body].
    /// Strings are UTF-8 with an int32 byte-length prefix. All integers are big-endian.
    /// </summary>
    internal static class FrameCodec
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);

        public static void WriteFrame(Stream stream, Frame frame)
        {
            if (stream == null) throw new ArgumentNullException("stream");
            if (frame == null) throw new ArgumentNullException("frame");

            byte[] body;
            if (frame.Kind == ProtocolConstants.KindChunk)
            {
                if (frame.Data == null || frame.Count <= 0 || frame.Offset < 0 ||
                    frame.Offset + frame.Count > frame.Data.Length)
                {
                    throw new InvalidDataException("Invalid chunk frame.");
                }
                if (frame.Count > ProtocolConstants.MaxChunkBytes)
                {
                    throw new InvalidDataException("Chunk frame is too large.");
                }

                body = new byte[13 + frame.Count];
                body[0] = frame.Kind;
                WriteInt64(body, 1, frame.Id);
                WriteInt32(body, 9, frame.Count);
                Buffer.BlockCopy(frame.Data, frame.Offset, body, 13, frame.Count);
            }
            else
            {
                using (MemoryStream ms = new MemoryStream())
                {
                    ms.WriteByte(frame.Kind);
                    WriteInt64(ms, frame.Id);
                    switch (frame.Kind)
                    {
                        case ProtocolConstants.KindRequest:
                            WriteString(ms, frame.Command);
                            WriteArgs(ms, frame.Args);
                            break;
                        case ProtocolConstants.KindResponse:
                            ms.WriteByte(frame.Ok ? (byte)1 : (byte)0);
                            WriteString(ms, frame.Error);
                            WriteArgs(ms, frame.Args);
                            break;
                        case ProtocolConstants.KindEnd:
                            break;
                        default:
                            throw new InvalidDataException("Unknown frame kind.");
                    }
                    body = ms.ToArray();
                }
            }

            if (body.Length > ProtocolConstants.MaxFrameBytes)
            {
                throw new InvalidDataException("Frame is too large.");
            }

            byte[] prefix = new byte[4];
            WriteInt32(prefix, 0, body.Length);
            stream.Write(prefix, 0, 4);
            stream.Write(body, 0, body.Length);
            stream.Flush();
        }

        /// <summary>Returns null only on a clean end-of-stream before the next frame.</summary>
        public static Frame ReadFrame(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException("stream");

            byte[] prefix = new byte[4];
            int first = stream.Read(prefix, 0, 4);
            if (first == 0) return null;
            ReadRemaining(stream, prefix, first, 4);

            int length = ReadInt32(prefix, 0);
            if (length < 9 || length > ProtocolConstants.MaxFrameBytes)
            {
                throw new InvalidDataException("Invalid frame length.");
            }

            byte[] body = new byte[length];
            ReadRemaining(stream, body, 0, length);

            int pos = 0;
            byte kind = ReadByteChecked(body, ref pos);
            long id = ReadInt64Checked(body, ref pos);

            Frame frame = new Frame();
            frame.Kind = kind;
            frame.Id = id;

            switch (kind)
            {
                case ProtocolConstants.KindRequest:
                    frame.Command = ReadStringChecked(body, ref pos);
                    frame.Args = ReadArgsChecked(body, ref pos);
                    break;

                case ProtocolConstants.KindResponse:
                    byte ok = ReadByteChecked(body, ref pos);
                    if (ok > 1) throw new InvalidDataException("Invalid response status.");
                    frame.Ok = ok == 1;
                    frame.Error = ReadStringChecked(body, ref pos);
                    frame.Args = ReadArgsChecked(body, ref pos);
                    break;

                case ProtocolConstants.KindChunk:
                    int count = ReadInt32Checked(body, ref pos);
                    if (count <= 0 || count > ProtocolConstants.MaxChunkBytes)
                    {
                        throw new InvalidDataException("Invalid chunk size.");
                    }
                    if (count > body.Length - pos)
                    {
                        throw new InvalidDataException("Truncated chunk frame.");
                    }
                    frame.Data = new byte[count];
                    Buffer.BlockCopy(body, pos, frame.Data, 0, count);
                    frame.Count = count;
                    pos += count;
                    break;

                case ProtocolConstants.KindEnd:
                    break;

                default:
                    throw new InvalidDataException("Unknown frame kind.");
            }

            if (pos != body.Length)
            {
                throw new InvalidDataException("Unexpected trailing bytes in frame.");
            }
            return frame;
        }

        private static void WriteArgs(Stream stream, string[] args)
        {
            if (args == null) args = new string[0];
            if (args.Length > ProtocolConstants.MaxArgs)
            {
                throw new InvalidDataException("Too many arguments in frame.");
            }
            WriteInt32(stream, args.Length);
            for (int i = 0; i < args.Length; i++)
            {
                WriteString(stream, args[i]);
            }
        }

        private static string[] ReadArgsChecked(byte[] body, ref int pos)
        {
            int count = ReadInt32Checked(body, ref pos);
            if (count < 0 || count > ProtocolConstants.MaxArgs)
            {
                throw new InvalidDataException("Invalid argument count.");
            }
            string[] args = new string[count];
            for (int i = 0; i < count; i++)
            {
                args[i] = ReadStringChecked(body, ref pos);
            }
            return args;
        }

        private static void WriteString(Stream stream, string value)
        {
            if (value == null) value = string.Empty;
            byte[] bytes = Utf8.GetBytes(value);
            if (bytes.Length > ProtocolConstants.MaxStringBytes)
            {
                throw new InvalidDataException("String is too long for a frame.");
            }
            WriteInt32(stream, bytes.Length);
            stream.Write(bytes, 0, bytes.Length);
        }

        private static string ReadStringChecked(byte[] body, ref int pos)
        {
            int length = ReadInt32Checked(body, ref pos);
            if (length < 0 || length > ProtocolConstants.MaxStringBytes || length > body.Length - pos)
            {
                throw new InvalidDataException("Invalid string length.");
            }
            string value = Utf8.GetString(body, pos, length);
            pos += length;
            return value;
        }

        private static byte ReadByteChecked(byte[] body, ref int pos)
        {
            if (pos < 0 || pos >= body.Length) throw new InvalidDataException("Truncated frame.");
            return body[pos++];
        }

        private static int ReadInt32Checked(byte[] body, ref int pos)
        {
            if (pos < 0 || body.Length - pos < 4) throw new InvalidDataException("Truncated frame.");
            int value = ReadInt32(body, pos);
            pos += 4;
            return value;
        }

        private static long ReadInt64Checked(byte[] body, ref int pos)
        {
            if (pos < 0 || body.Length - pos < 8) throw new InvalidDataException("Truncated frame.");
            long value = ReadInt64(body, pos);
            pos += 8;
            return value;
        }

        private static void ReadRemaining(Stream stream, byte[] buffer, int alreadyRead, int total)
        {
            int got = alreadyRead;
            while (got < total)
            {
                int n = stream.Read(buffer, got, total - got);
                if (n <= 0) throw new EndOfStreamException("The connection was closed in the middle of a frame.");
                got += n;
            }
        }

        private static void WriteInt32(Stream stream, int value)
        {
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteInt64(Stream stream, long value)
        {
            stream.WriteByte((byte)(value >> 56));
            stream.WriteByte((byte)(value >> 48));
            stream.WriteByte((byte)(value >> 40));
            stream.WriteByte((byte)(value >> 32));
            stream.WriteByte((byte)(value >> 24));
            stream.WriteByte((byte)(value >> 16));
            stream.WriteByte((byte)(value >> 8));
            stream.WriteByte((byte)value);
        }

        private static void WriteInt32(byte[] buffer, int offset, int value)
        {
            buffer[offset] = (byte)(value >> 24);
            buffer[offset + 1] = (byte)(value >> 16);
            buffer[offset + 2] = (byte)(value >> 8);
            buffer[offset + 3] = (byte)value;
        }

        private static void WriteInt64(byte[] buffer, int offset, long value)
        {
            buffer[offset] = (byte)(value >> 56);
            buffer[offset + 1] = (byte)(value >> 48);
            buffer[offset + 2] = (byte)(value >> 40);
            buffer[offset + 3] = (byte)(value >> 32);
            buffer[offset + 4] = (byte)(value >> 24);
            buffer[offset + 5] = (byte)(value >> 16);
            buffer[offset + 6] = (byte)(value >> 8);
            buffer[offset + 7] = (byte)value;
        }

        private static int ReadInt32(byte[] buffer, int offset)
        {
            return (buffer[offset] << 24) | (buffer[offset + 1] << 16) |
                   (buffer[offset + 2] << 8) | buffer[offset + 3];
        }

        private static long ReadInt64(byte[] buffer, int offset)
        {
            return ((long)buffer[offset] << 56) | ((long)buffer[offset + 1] << 48) |
                   ((long)buffer[offset + 2] << 40) | ((long)buffer[offset + 3] << 32) |
                   ((long)buffer[offset + 4] << 24) | ((long)buffer[offset + 5] << 16) |
                   ((long)buffer[offset + 6] << 8) | buffer[offset + 7];
        }
    }

    internal static class SecurityUtil
    {
        public static string Sha256Hex(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(data));
            }
        }

        public static string Sha256Hex(string text)
        {
            return Sha256Hex(Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        public static string ToHex(byte[] bytes)
        {
            StringBuilder sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        public static string NormalizeFingerprint(string fingerprint)
        {
            if (fingerprint == null) return string.Empty;
            StringBuilder sb = new StringBuilder(fingerprint.Length);
            for (int i = 0; i < fingerprint.Length; i++)
            {
                char c = fingerprint[i];
                if (c == ':' || c == '-' || char.IsWhiteSpace(c)) continue;
                sb.Append(char.ToUpperInvariant(c));
            }
            return sb.ToString();
        }

        public static bool IsHex(string value, int expectedLength)
        {
            if (value == null || value.Length != expectedLength) return false;
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool hex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!hex) return false;
            }
            return true;
        }

        /// <summary>Compares two secrets without leaking their contents through timing.</summary>
        public static bool FixedTimeEquals(string a, string b)
        {
            byte[] ha;
            byte[] hb;
            using (SHA256 sha = SHA256.Create())
            {
                ha = sha.ComputeHash(Encoding.UTF8.GetBytes(a ?? string.Empty));
                hb = sha.ComputeHash(Encoding.UTF8.GetBytes(b ?? string.Empty));
            }
            int diff = ha.Length ^ hb.Length;
            for (int i = 0; i < ha.Length && i < hb.Length; i++)
            {
                diff |= ha[i] ^ hb[i];
            }
            return diff == 0;
        }

        public static bool CertificateMatchesPin(X509Certificate certificate, string expectedFingerprint)
        {
            if (certificate == null) return false;
            string expected = NormalizeFingerprint(expectedFingerprint);
            if (!IsHex(expected, 64)) return false;
            try
            {
                string actual = Sha256Hex(certificate.GetRawCertData()).ToUpperInvariant();
                return FixedTimeEquals(actual, expected);
            }
            catch
            {
                return false;
            }
        }
    }

    internal sealed class IniFile
    {
        private readonly Dictionary<string, string> _values =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public static IniFile Load(string path)
        {
            IniFile ini = new IniFile();
            if (!File.Exists(path)) return ini;

            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';' || line[0] == '[') continue;
                int index = line.IndexOf('=');
                if (index <= 0) continue;
                string key = line.Substring(0, index).Trim();
                string value = line.Substring(index + 1).Trim();
                if (key.Length > 0) ini._values[key] = value;
            }
            return ini;
        }

        public string Get(string key, string defaultValue)
        {
            string value;
            return _values.TryGetValue(key, out value) ? value : defaultValue;
        }

        public string GetRequired(string key)
        {
            string value;
            if (!_values.TryGetValue(key, out value) || value.Length == 0)
            {
                throw new InvalidDataException("Missing required configuration value: " + key);
            }
            return value;
        }

        public int GetInt(string key, int defaultValue, int min, int max)
        {
            string raw = Get(key, null);
            if (raw == null || raw.Length == 0) return defaultValue;
            int value;
            if (!int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value) ||
                value < min || value > max)
            {
                throw new InvalidDataException("Configuration value '" + key + "' must be between " + min + " and " + max + ".");
            }
            return value;
        }
    }
}
