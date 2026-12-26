using System;
using System.Collections.Generic;
using System.IO;

namespace RemoteFileManager.Agent
{
    /// <summary>
    /// All file operations go through this class. It confines every request to the
    /// configured shared folder, rejects traversal and reparse points, and never
    /// allows modifying the shared folder root itself.
    /// </summary>
    internal sealed class RemoteFileSystem
    {
        private readonly string _root;

        public string Root { get { return _root; } }

        public RemoteFileSystem(string root)
        {
            if (string.IsNullOrEmpty(root)) throw new ArgumentNullException("root");
            _root = AgentConfig.NormalizeRoot(root);
        }

        public string Resolve(string relativePath, bool allowRoot)
        {
            string rel = (relativePath ?? string.Empty).Replace('/', '\\');
            string[] rawParts = rel.Split('\\');
            List<string> parts = new List<string>();
            for (int i = 0; i < rawParts.Length; i++)
            {
                string part = rawParts[i];
                if (part.Length == 0) continue;
                ValidateExistingSegment(part);
                parts.Add(part);
            }

            if (!allowRoot && parts.Count == 0)
            {
                throw new InvalidOperationException("The shared folder root cannot be modified.");
            }

            string candidate = _root;
            for (int i = 0; i < parts.Count; i++)
            {
                candidate = Path.Combine(candidate, parts[i]);
            }
            candidate = Path.GetFullPath(candidate);

            if (!IsContained(candidate))
            {
                throw new UnauthorizedAccessException("Path is outside the shared folder.");
            }

            // Walk every existing component below the root and refuse symlinks/junctions.
            string current = _root;
            for (int i = 0; i < parts.Count; i++)
            {
                current = Path.Combine(current, parts[i]);
                if (File.Exists(current) || Directory.Exists(current))
                {
                    FileAttributes attributes = File.GetAttributes(current);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        throw new UnauthorizedAccessException("Symlinks and junctions are not accessible through the shared folder.");
                    }
                }
                else
                {
                    break;
                }
            }
            return candidate;
        }

        public RemoteListing List(string relativePath)
        {
            string full = Resolve(relativePath, true);
            if (!Directory.Exists(full))
            {
                if (File.Exists(full)) throw new IOException("The path is a file, not a folder.");
                throw new DirectoryNotFoundException("Folder not found.");
            }

            FileSystemInfo[] infos = new DirectoryInfo(full).GetFileSystemInfos();
            List<RemoteEntry> entries = new List<RemoteEntry>(infos.Length);
            bool truncated = false;

            for (int i = 0; i < infos.Length; i++)
            {
                FileSystemInfo info = infos[i];
                try
                {
                    FileAttributes attributes = info.Attributes;
                    if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                    if (entries.Count >= ProtocolConstants.MaxListEntries)
                    {
                        truncated = true;
                        break;
                    }

                    RemoteEntry entry = new RemoteEntry();
                    entry.Name = info.Name;
                    entry.IsDirectory = (attributes & FileAttributes.Directory) != 0;
                    entry.Size = entry.IsDirectory ? 0 : ((FileInfo)info).Length;
                    entry.LastWriteUtcTicks = info.LastWriteTimeUtc.Ticks;
                    entries.Add(entry);
                }
                catch (IOException)
                {
                    // An entry vanished while listing; simply skip it.
                }
                catch (UnauthorizedAccessException)
                {
                    // The entry cannot be inspected; simply skip it.
                }
            }

            entries.Sort(delegate(RemoteEntry a, RemoteEntry b)
            {
                if (a.IsDirectory != b.IsDirectory) return a.IsDirectory ? -1 : 1;
                return StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
            });

            RemoteListing listing = new RemoteListing();
            listing.Entries = entries;
            listing.Truncated = truncated;
            return listing;
        }

        public void CreateDirectory(string relativePath)
        {
            string full = Resolve(relativePath, false);
            if (File.Exists(full) || Directory.Exists(full))
            {
                throw new IOException("An item with that name already exists.");
            }
            string parent = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
            {
                throw new DirectoryNotFoundException("The destination folder does not exist.");
            }
            Directory.CreateDirectory(full);
        }

        public void Rename(string relativePath, string newName)
        {
            ValidateNewName(newName);
            string full = Resolve(relativePath, false);
            bool isDirectory = Directory.Exists(full);
            if (!isDirectory && !File.Exists(full))
            {
                throw new FileNotFoundException("The item no longer exists.");
            }

            string parent = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(parent)) throw new InvalidOperationException("Cannot rename this item.");
            string destination = Path.GetFullPath(Path.Combine(parent, newName));
            if (!IsContained(destination))
            {
                throw new UnauthorizedAccessException("Path is outside the shared folder.");
            }
            if (destination.Equals(full, StringComparison.Ordinal)) return;

            bool destinationExists = File.Exists(destination) || Directory.Exists(destination);
            if (destinationExists)
            {
                if (!destination.Equals(full, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException("An item with the new name already exists.");
                }

                // Case-only rename: go through a temporary name.
                string temporary = Path.Combine(parent, ".rfm-rename-" + Guid.NewGuid().ToString("N"));
                if (isDirectory)
                {
                    Directory.Move(full, temporary);
                    try
                    {
                        Directory.Move(temporary, destination);
                    }
                    catch
                    {
                        try { Directory.Move(temporary, full); } catch { }
                        throw;
                    }
                }
                else
                {
                    File.Move(full, temporary);
                    try
                    {
                        File.Move(temporary, destination);
                    }
                    catch
                    {
                        try { File.Move(temporary, full); } catch { }
                        throw;
                    }
                }
                return;
            }

            if (isDirectory) Directory.Move(full, destination);
            else File.Move(full, destination);
        }

        public void Delete(string relativePath, bool recursive)
        {
            string full = Resolve(relativePath, false);
            if (Directory.Exists(full))
            {
                Directory.Delete(full, recursive);
                return;
            }
            if (File.Exists(full))
            {
                File.Delete(full);
                return;
            }
            throw new FileNotFoundException("The item no longer exists.");
        }

        public FileStream OpenRead(string relativePath, out long length)
        {
            string full = Resolve(relativePath, false);
            if (Directory.Exists(full)) throw new IOException("The selected item is a folder.");
            if (!File.Exists(full)) throw new FileNotFoundException("File not found.");
            FileStream stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read,
                ProtocolConstants.ChunkSize, FileOptions.SequentialScan);
            try
            {
                length = stream.Length;
                return stream;
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public FileStream BeginUpload(string relativePath, out string finalPath, out string tempPath)
        {
            string full = Resolve(relativePath, false);
            if (Directory.Exists(full)) throw new IOException("A folder with that name already exists.");
            string parent = Path.GetDirectoryName(full);
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent))
            {
                throw new DirectoryNotFoundException("The destination folder does not exist.");
            }

            string temp = Path.Combine(parent, ".rfm-upload-" + Guid.NewGuid().ToString("N") + ".tmp");
            FileStream stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                ProtocolConstants.ChunkSize, FileOptions.SequentialScan);
            finalPath = full;
            tempPath = temp;
            return stream;
        }

        public void CommitUpload(string tempPath, string finalPath)
        {
            if (File.Exists(finalPath))
            {
                // Atomic replace on the same volume; the old file survives a failed upload.
                File.Replace(tempPath, finalPath, null, true);
            }
            else
            {
                File.Move(tempPath, finalPath);
            }
        }

        public void TryDeleteFile(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path)) File.Delete(path);
            }
            catch
            {
                // Best-effort cleanup of a temporary upload file.
            }
        }

        public static void ValidateNewName(string name)
        {
            if (string.IsNullOrEmpty(name)) throw new InvalidOperationException("The name cannot be empty.");
            if (name.Length > 255) throw new InvalidOperationException("The name is too long.");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new InvalidOperationException("The name contains characters that are not allowed in Windows file names.");
            }
            char last = name[name.Length - 1];
            if (last == '.' || last == ' ') throw new InvalidOperationException("The name cannot end with a dot or a space.");
            if (IsReservedDeviceName(name))
            {
                throw new InvalidOperationException("The name is reserved by Windows.");
            }
        }

        private static void ValidateExistingSegment(string segment)
        {
            if (segment == "." || segment == "..")
            {
                throw new UnauthorizedAccessException("Relative path segments are not allowed.");
            }
            if (segment.Length > 255 || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            {
                throw new UnauthorizedAccessException("The path contains an invalid name.");
            }
            char last = segment[segment.Length - 1];
            if (last == '.' || last == ' ') throw new UnauthorizedAccessException("The path contains an invalid name.");
            if (IsReservedDeviceName(segment)) throw new UnauthorizedAccessException("The path contains a reserved Windows name.");
        }

        private static bool IsReservedDeviceName(string name)
        {
            int dot = name.IndexOf('.');
            string stem = (dot >= 0 ? name.Substring(0, dot) : name).TrimEnd(' ');
            if (stem.Length == 0) return false;
            string upper = stem.ToUpperInvariant();
            if (upper == "CON" || upper == "PRN" || upper == "AUX" || upper == "NUL") return true;
            if (upper.Length == 4 &&
                (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) &&
                upper[3] >= '1' && upper[3] <= '9')
            {
                return true;
            }
            // Windows also treats COM¹, COM², COM³ and LPT¹, LPT², LPT³ as reserved.
            if (upper.Length == 4 &&
                (upper.StartsWith("COM", StringComparison.Ordinal) || upper.StartsWith("LPT", StringComparison.Ordinal)) &&
                (upper[3] == '\u00B9' || upper[3] == '\u00B2' || upper[3] == '\u00B3'))
            {
                return true;
            }
            return false;
        }

        private bool IsContained(string candidate)
        {
            if (candidate.Equals(_root, StringComparison.OrdinalIgnoreCase)) return true;
            string prefix = _root.EndsWith("\\", StringComparison.Ordinal) ? _root : _root + "\\";
            return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
        }
    }
}
