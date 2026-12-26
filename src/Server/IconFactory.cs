using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace RemoteFileManager.Server
{
    internal enum FileIconKind
    {
        Folder = 0,
        Text = 1,
        Document = 2,
        Pdf = 3,
        Image = 4,
        Video = 5,
        Audio = 6,
        Archive = 7,
        Code = 8,
        Spreadsheet = 9,
        Presentation = 10,
        Application = 11,
        Generic = 12
    }

    /// <summary>
    /// Draws crisp Fluent-style icons at runtime from embedded fonts. All bitmaps
    /// are cached for the lifetime of the process.
    /// </summary>
    internal static class IconFactory
    {
        public const int FileIconCount = 13;

        private const string ResourceRegular = "RemoteFileManager.Resources.FluentRegular.ttf";
        private const string ResourceFilled = "RemoteFileManager.Resources.FluentFilled.ttf";
        private const string ResourceLogo = "RemoteFileManager.Resources.logo.png";

        // Segoe Fluent icon glyphs (Fluent System Icons, MIT License).
        private const int GlyphArrowUp = 0xF19C;
        private const int GlyphArrowClockwise = 0xF13E;
        private const int GlyphArrowUpload = 0xF1A5;
        private const int GlyphArrowDownload = 0xF151;
        private const int GlyphFolderAdd = 0xF41D;
        private const int GlyphRename = 0xF66A;
        private const int GlyphDelete = 0xF34D;
        private const int GlyphDesktop = 0xF35A;
        private const int GlyphFolder = 0xF419;
        private const int GlyphShieldCheck = 0xEAC9;
        private const int GlyphCheckmark = 0xF295;
        private const int GlyphDismiss = 0xF36A;
        private const int GlyphCopy = 0xF32C;
        private const int GlyphFolderOpen = 0xF42F;
        private const int GlyphFlash = 0xE619;
        private const int GlyphUndo = 0xF19A;
        private const int GlyphDocument = 0xF379;
        private const int GlyphPerson = 0xF5BE;
        private const int GlyphSettings = 0xF6AA;
        private const int GlyphWindow = 0xEE5E;
        private const int GlyphApps = 0xF134;
        private const int GlyphDrive = 0xF0306;
        private const int GlyphBroom = 0xF202;
        private const int GlyphPlay = 0xF606;
        private const int GlyphTerminal = 0xEB46;
        private const int GlyphPencil = 0xF585;
        private const int GlyphTrash = 0xF34D;  // same as Delete
        private const int GlyphEye = 0xE5F3;
        private const int GlyphImage = 0xF489;
        private const int GlyphPdf = 0xF3AD;
        private const int GlyphChevronLeft = 0xF2AB;
        private const int GlyphChevronRight = 0xF2B1;
        private const int GlyphZoomIn = 0xF8C5;
        private const int GlyphScaleFit = 0xF68A;

        // Filled variants.
        private const int FillFolder = 0xF41D;
        private const int FillDocumentText = 0xE564;
        private const int FillDocument = 0xF379;
        private const int FillDocumentPdf = 0xF3AD;
        private const int FillImage = 0xF490;
        private const int FillVideo = 0xF865;
        private const int FillMusic = 0xE860;
        private const int FillArchive = 0xF13A;
        private const int FillCode = 0xF2F0;
        private const int FillTable = 0xF776;
        private const int FillSlideText = 0xF6F5;
        private const int FillAppGeneric = 0xF124;

        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Bitmap> Cache = new Dictionary<string, Bitmap>();
        private static readonly Dictionary<string, Bitmap> ToolCache = new Dictionary<string, Bitmap>();

        private static bool _initialized;
        private static PrivateFontCollection _regularCollection;
        private static PrivateFontCollection _filledCollection;
        private static FontFamily _regular;
        private static FontFamily _filled;
        private static IntPtr _regularMemory;
        private static IntPtr _filledMemory;
        private static Image _logo;
        private static Bitmap _agentTile36;
        private static Bitmap _sectionTile22;

        public static void Initialize()
        {
            lock (Sync)
            {
                if (_initialized) return;
                _initialized = true;
                try { LoadFonts(); } catch { }
                try { _logo = LoadImage(ResourceLogo); } catch { }
            }
        }

        public static Image LogoImage
        {
            get
            {
                Initialize();
                return _logo;
            }
        }

        public static Bitmap GetFileIcon(FileIconKind kind)
        {
            Initialize();
            string key = "file:" + ((int)kind).ToString();
            lock (Sync)
            {
                Bitmap cached;
                if (Cache.TryGetValue(key, out cached)) return cached;
                Bitmap created = BuildFileIcon(kind);
                Cache[key] = created;
                return created;
            }
        }

        public static Bitmap GetToolIcon(string key)
        {
            Initialize();
            lock (Sync)
            {
                Bitmap cached;
                if (ToolCache.TryGetValue(key, out cached)) return cached;
                Bitmap created = BuildToolIcon(key);
                ToolCache[key] = created;
                return created;
            }
        }

        public static Bitmap GetMonochromeToolIcon(string key, Color color)
        {
            Initialize();
            string cacheKey = "mono:" + key + ":" + color.ToArgb().ToString();
            lock (Sync)
            {
                Bitmap cached;
                if (ToolCache.TryGetValue(cacheKey, out cached)) return cached;
                Bitmap created = NewCanvas(20);
                using (Graphics g = BeginGraphics(created))
                {
                    int glyph = GlyphForTool(key);
                    if (glyph != 0)
                    {
                        DrawGlyphFitted(g, _regular, glyph, new RectangleF(1.5f, 1.5f, 17f, 17f), color, 0, 0f);
                    }
                }
                ToolCache[cacheKey] = created;
                return created;
            }
        }

        /// <summary>Returns a 16x16 icon suitable for ContextMenuStrip items.</summary>
        public static Bitmap GetMenuIcon(string key, Color color)
        {
            Initialize();
            string cacheKey = "menu:" + key + ":" + color.ToArgb().ToString();
            lock (Sync)
            {
                Bitmap cached;
                if (ToolCache.TryGetValue(cacheKey, out cached)) return cached;
                Bitmap created = NewCanvas(16);
                using (Graphics g = BeginGraphics(created))
                {
                    int glyph = GlyphForTool(key);
                    if (glyph != 0)
                    {
                        DrawGlyphFitted(g, _regular, glyph, new RectangleF(0.5f, 0.5f, 15f, 15f), color, 0, 0f);
                    }
                }
                ToolCache[cacheKey] = created;
                return created;
            }
        }

        private static int GlyphForTool(string key)
        {
            switch (key)
            {
                case "upload": return GlyphArrowUpload;
                case "download": return GlyphArrowDownload;
                case "newfolder": return GlyphFolderAdd;
                case "rename": return GlyphRename;
                case "delete": return GlyphDelete;
                case "up": return GlyphArrowUp;
                case "refresh": return GlyphArrowClockwise;
                case "folder": return GlyphFolder;
                case "shield": return GlyphShieldCheck;
                case "check": return GlyphCheckmark;
                case "dismiss": return GlyphDismiss;
                case "copy": return GlyphCopy;
                case "openfolder": return GlyphFolderOpen;
                case "build": return GlyphFlash;
                case "reset": return GlyphUndo;
                case "desktop": return GlyphDesktop;
                case "document": return GlyphDocument;
                case "person": return GlyphPerson;
                case "settings": return GlyphSettings;
                case "window": return GlyphWindow;
                case "apps": return GlyphApps;
                case "drive": return GlyphDrive;
                case "temp": return GlyphBroom;
                case "play": return GlyphPlay;
                case "player-play": return GlyphPlay;
                case "terminal": return GlyphTerminal;
                case "pencil": return GlyphPencil;
                case "trash": return GlyphDelete;
                case "eraser": return GlyphBroom;
                case "eye": return GlyphEye;
                case "image": return GlyphImage;
                case "pdf": return GlyphPdf;
                case "chevronleft": return GlyphChevronLeft;
                case "chevronright": return GlyphChevronRight;
                case "zoom": return GlyphZoomIn;
                case "fit": return GlyphScaleFit;
                default: return 0;
            }
        }

        /// <summary>Creates a colored rounded badge with a white glyph (used by the dark dialogs).</summary>
        public static Bitmap CreateBadge(string iconKey, Color topColor, Color bottomColor, int size)
        {
            Initialize();
            Bitmap bmp = NewCanvas(size);
            using (Graphics g = BeginGraphics(bmp))
            {
                float s = size / 24f;
                float margin = Math.Max(1f, 1.6f * s);
                RectangleF tile = new RectangleF(margin, margin, size - 2f * margin, size - 2f * margin);
                using (GraphicsPath tilePath = RoundedRect(tile, 6.4f * s))
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(
                        new PointF(tile.Left, tile.Top), new PointF(tile.Right, tile.Bottom), topColor, bottomColor))
                    {
                        fill.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(fill, tilePath);
                    }
                    using (Pen border = new Pen(Color.FromArgb(50, 255, 255, 255), Math.Max(1f, 0.8f * s)))
                    {
                        using (GraphicsPath inner = RoundedRect(RectangleF.Inflate(tile, -0.5f * s, -0.5f * s), 6f * s))
                        {
                            g.DrawPath(border, inner);
                        }
                    }
                }
                int glyph = GlyphForTool(iconKey);
                if (glyph != 0)
                {
                    float glyphSize = size * 0.54f;
                    DrawGlyphFitted(g, _regular, glyph,
                        new RectangleF((size - glyphSize) / 2f, (size - glyphSize) / 2f, glyphSize, glyphSize),
                        Color.White, 40, Math.Max(0.8f, 0.7f * s));
                }
            }
            return bmp;
        }

        public static Bitmap GetAgentTile()
        {
            Initialize();
            lock (Sync)
            {
                if (_agentTile36 == null)
                {
                    _agentTile36 = CreateTiledIcon(GlyphDesktop, Color.FromArgb(59, 130, 246), Color.FromArgb(29, 78, 216), 36);
                }
                return _agentTile36;
            }
        }

        public static Bitmap GetSectionTile()
        {
            Initialize();
            lock (Sync)
            {
                if (_sectionTile22 == null)
                {
                    _sectionTile22 = CreateTiledIcon(GlyphDesktop, Color.FromArgb(37, 99, 235), Color.FromArgb(30, 64, 175), 22);
                }
                return _sectionTile22;
            }
        }

        public static string GetFileKindLabel(FileIconKind kind)
        {
            switch (kind)
            {
                case FileIconKind.Folder: return "مجلد";
                case FileIconKind.Text: return "ملف نصي";
                case FileIconKind.Document: return "مستند";
                case FileIconKind.Pdf: return "PDF";
                case FileIconKind.Image: return "صورة";
                case FileIconKind.Video: return "فيديو";
                case FileIconKind.Audio: return "صوت";
                case FileIconKind.Archive: return "أرشيف";
                case FileIconKind.Code: return "شيفرة";
                case FileIconKind.Spreadsheet: return "جدول";
                case FileIconKind.Presentation: return "عرض";
                case FileIconKind.Application: return "تطبيق";
                default: return "ملف";
            }
        }

        public static FileIconKind GetFileKind(string name, bool isDirectory)
        {
            if (isDirectory) return FileIconKind.Folder;
            string ext = Path.GetExtension(name ?? string.Empty).ToLowerInvariant();
            switch (ext)
            {
                case ".txt": case ".md": case ".markdown": case ".log": case ".ini": case ".cfg":
                case ".conf": case ".nfo": case ".srt": case ".sub": case ".asc":
                    return FileIconKind.Text;

                case ".doc": case ".docx": case ".odt": case ".rtf": case ".wps": case ".pages":
                    return FileIconKind.Document;

                case ".pdf":
                    return FileIconKind.Pdf;

                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp": case ".webp":
                case ".tif": case ".tiff": case ".ico": case ".svg": case ".heic": case ".raw": case ".psd":
                    return FileIconKind.Image;

                case ".mp4": case ".mkv": case ".avi": case ".mov": case ".wmv": case ".flv":
                case ".webm": case ".m4v": case ".mpg": case ".mpeg": case ".3gp": case ".m2ts":
                    return FileIconKind.Video;

                case ".mp3": case ".wav": case ".flac": case ".aac": case ".ogg": case ".wma":
                case ".m4a": case ".opus": case ".mid": case ".midi": case ".amr":
                    return FileIconKind.Audio;

                case ".zip": case ".rar": case ".7z": case ".tar": case ".gz": case ".bz2":
                case ".xz": case ".iso": case ".cab": case ".arj": case ".lz": case ".zst": case ".tgz":
                    return FileIconKind.Archive;

                case ".cs": case ".js": case ".ts": case ".jsx": case ".tsx": case ".py": case ".java":
                case ".c": case ".h": case ".cpp": case ".hpp": case ".php": case ".rb": case ".go":
                case ".rs": case ".swift": case ".kt": case ".html": case ".htm": case ".css": case ".scss":
                case ".xml": case ".json": case ".yaml": case ".yml": case ".sql": case ".sh": case ".bash":
                case ".ps1": case ".bat": case ".cmd": case ".vbs": case ".asm": case ".lua": case ".pl": case ".r":
                    return FileIconKind.Code;

                case ".xls": case ".xlsx": case ".xlsm": case ".ods": case ".csv": case ".tsv": case ".numbers":
                    return FileIconKind.Spreadsheet;

                case ".ppt": case ".pptx": case ".odp": case ".pps": case ".ppsx": case ".key":
                    return FileIconKind.Presentation;

                case ".exe": case ".msi": case ".com": case ".dll": case ".sys": case ".scr":
                case ".appx": case ".msix": case ".jar":
                    return FileIconKind.Application;

                default:
                    return FileIconKind.Generic;
            }
        }

        private static void LoadFonts()
        {
            byte[] regularBytes = ReadBytes(ResourceRegular);
            if (regularBytes != null)
            {
                _regularMemory = Marshal.AllocCoTaskMem(regularBytes.Length);
                Marshal.Copy(regularBytes, 0, _regularMemory, regularBytes.Length);
                _regularCollection = new PrivateFontCollection();
                _regularCollection.AddMemoryFont(_regularMemory, regularBytes.Length);
                if (_regularCollection.Families.Length > 0) _regular = _regularCollection.Families[0];
            }

            byte[] filledBytes = ReadBytes(ResourceFilled);
            if (filledBytes != null)
            {
                _filledMemory = Marshal.AllocCoTaskMem(filledBytes.Length);
                Marshal.Copy(filledBytes, 0, _filledMemory, filledBytes.Length);
                _filledCollection = new PrivateFontCollection();
                _filledCollection.AddMemoryFont(_filledMemory, filledBytes.Length);
                if (_filledCollection.Families.Length > 0) _filled = _filledCollection.Families[0];
            }
            if (_filled == null) _filled = _regular;
            if (_regular == null) _regular = _filled;
        }

        private static byte[] ReadBytes(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null) return null;
                byte[] data = new byte[stream.Length];
                int offset = 0;
                while (offset < data.Length)
                {
                    int read = stream.Read(data, offset, data.Length - offset);
                    if (read <= 0) break;
                    offset += read;
                }
                return data;
            }
        }

        private static Image LoadImage(string resourceName)
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
            {
                if (stream == null) return null;
                using (Image image = Image.FromStream(stream))
                {
                    return new Bitmap(image);
                }
            }
        }

        private static Bitmap BuildFileIcon(FileIconKind kind)
        {
            Bitmap bmp = NewCanvas(24);
            using (Graphics g = BeginGraphics(bmp))
            {
                switch (kind)
                {
                    case FileIconKind.Folder:
                        DrawFolder(g, 24);
                        break;

                    case FileIconKind.Text:
                        DrawTile(g, FillDocumentText, Color.FromArgb(96, 165, 250), Color.FromArgb(37, 99, 235), 24);
                        break;

                    case FileIconKind.Document:
                        DrawTile(g, FillDocumentText, Color.FromArgb(59, 130, 246), Color.FromArgb(29, 78, 216), 24);
                        break;

                    case FileIconKind.Pdf:
                        DrawTile(g, FillDocumentPdf, Color.FromArgb(248, 113, 113), Color.FromArgb(220, 38, 38), 24);
                        break;

                    case FileIconKind.Image:
                        DrawTile(g, FillImage, Color.FromArgb(52, 211, 153), Color.FromArgb(5, 150, 105), 24);
                        break;

                    case FileIconKind.Video:
                        DrawTile(g, FillVideo, Color.FromArgb(167, 139, 250), Color.FromArgb(124, 58, 237), 24);
                        break;

                    case FileIconKind.Audio:
                        DrawTile(g, FillMusic, Color.FromArgb(244, 114, 182), Color.FromArgb(219, 39, 119), 24);
                        break;

                    case FileIconKind.Archive:
                        DrawTile(g, FillArchive, Color.FromArgb(251, 191, 36), Color.FromArgb(217, 119, 6), 24);
                        break;

                    case FileIconKind.Code:
                        DrawTile(g, FillCode, Color.FromArgb(56, 189, 248), Color.FromArgb(2, 132, 199), 24);
                        break;

                    case FileIconKind.Spreadsheet:
                        DrawTile(g, FillTable, Color.FromArgb(74, 222, 128), Color.FromArgb(22, 163, 74), 24);
                        break;

                    case FileIconKind.Presentation:
                        DrawTile(g, FillSlideText, Color.FromArgb(251, 146, 60), Color.FromArgb(234, 88, 12), 24);
                        break;

                    case FileIconKind.Application:
                        DrawTile(g, FillAppGeneric, Color.FromArgb(148, 163, 184), Color.FromArgb(71, 85, 105), 24);
                        break;

                    default:
                        DrawTile(g, FillDocument, Color.FromArgb(148, 163, 184), Color.FromArgb(100, 116, 139), 24);
                        break;
                }
            }
            return bmp;
        }

        private static Bitmap BuildToolIcon(string key)
        {
            Bitmap bmp = NewCanvas(20);
            int glyph = 0;
            Color color = Color.FromArgb(51, 65, 85);
            switch (key)
            {
                case "upload": glyph = GlyphArrowUpload; color = Color.FromArgb(37, 99, 235); break;
                case "download": glyph = GlyphArrowDownload; color = Color.FromArgb(5, 150, 105); break;
                case "newfolder": glyph = GlyphFolderAdd; color = Color.FromArgb(217, 119, 6); break;
                case "rename": glyph = GlyphRename; color = Color.FromArgb(124, 58, 237); break;
                case "delete": glyph = GlyphDelete; color = Color.FromArgb(220, 38, 38); break;
                case "up": glyph = GlyphArrowUp; color = Color.FromArgb(51, 65, 85); break;
                case "refresh": glyph = GlyphArrowClockwise; color = Color.FromArgb(2, 132, 199); break;
                case "folder": glyph = GlyphFolder; color = Color.FromArgb(245, 158, 11); break;
                case "shield": glyph = GlyphShieldCheck; color = Color.FromArgb(16, 185, 129); break;
                case "check": glyph = GlyphCheckmark; color = Color.White; break;
                case "dismiss": glyph = GlyphDismiss; color = Color.FromArgb(71, 85, 105); break;
                case "copy": glyph = GlyphCopy; color = Color.FromArgb(203, 213, 225); break;
                case "openfolder": glyph = GlyphFolderOpen; color = Color.White; break;
                case "build": glyph = GlyphFlash; color = Color.White; break;
                case "reset": glyph = GlyphUndo; color = Color.FromArgb(203, 213, 225); break;
                case "desktop": glyph = GlyphDesktop; color = Color.FromArgb(125, 211, 252); break;
                case "document": glyph = GlyphDocument; color = Color.FromArgb(147, 197, 253); break;
                case "person": glyph = GlyphPerson; color = Color.FromArgb(196, 181, 253); break;
                case "settings": glyph = GlyphSettings; color = Color.FromArgb(253, 230, 138); break;
                case "window": glyph = GlyphWindow; color = Color.FromArgb(125, 211, 252); break;
                case "apps": glyph = GlyphApps; color = Color.FromArgb(134, 239, 172); break;
                case "drive": glyph = GlyphDrive; color = Color.FromArgb(203, 213, 225); break;
                case "temp": glyph = GlyphBroom; color = Color.FromArgb(253, 186, 116); break;
                case "play": glyph = GlyphPlay; color = Color.FromArgb(125, 211, 252); break;
            }

            using (Graphics g = BeginGraphics(bmp))
            {
                if (glyph != 0)
                {
                    DrawGlyphFitted(g, _regular, glyph, new RectangleF(1.5f, 1.5f, 17f, 17f), color, 0, 0f);
                }
            }
            return bmp;
        }

        private static Bitmap CreateTiledIcon(int glyph, Color topColor, Color bottomColor, int size)
        {
            Bitmap bmp = NewCanvas(size);
            using (Graphics g = BeginGraphics(bmp))
            {
                DrawTile(g, glyph, topColor, bottomColor, size);
            }
            return bmp;
        }

        private static void DrawTile(Graphics g, int glyph, Color topColor, Color bottomColor, int size)
        {
            float s = size / 24f;
            float margin = Math.Max(1f, 2f * s);
            RectangleF tile = new RectangleF(margin, margin, size - 2f * margin, size - 2f * margin);
            float radius = 6.2f * s;

            using (GraphicsPath shadowPath = RoundedRect(new RectangleF(tile.X, tile.Y + Math.Max(1f, 1.2f * s), tile.Width, tile.Height), radius))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(34, 15, 23, 42)))
            {
                g.FillPath(shadow, shadowPath);
            }

            using (GraphicsPath tilePath = RoundedRect(tile, radius))
            {
                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new PointF(tile.Left, tile.Top), new PointF(tile.Right, tile.Bottom), topColor, bottomColor))
                {
                    g.FillPath(fill, tilePath);
                }

                // Subtle top gloss to give the tile depth.
                GraphicsState state = g.Save();
                g.SetClip(tilePath);
                using (LinearGradientBrush gloss = new LinearGradientBrush(
                    new PointF(0, tile.Top), new PointF(0, tile.Top + tile.Height * 0.55f),
                    Color.FromArgb(36, 255, 255, 255), Color.FromArgb(0, 255, 255, 255)))
                {
                    gloss.WrapMode = WrapMode.TileFlipXY;
                    g.FillRectangle(gloss, tile.Left, tile.Top, tile.Width, tile.Height * 0.55f);
                }
                g.Restore(state);

                if (size >= 20)
                {
                    using (Pen border = new Pen(Color.FromArgb(48, 255, 255, 255), Math.Max(1f, 0.9f * s)))
                    {
                        using (GraphicsPath inner = RoundedRect(RectangleF.Inflate(tile, -0.6f * s, -0.6f * s), radius - 0.6f * s))
                        {
                            g.DrawPath(border, inner);
                        }
                    }
                }
            }

            float glyphSize = size * 0.50f;
            RectangleF target = new RectangleF((size - glyphSize) / 2f, (size - glyphSize) / 2f, glyphSize, glyphSize);
            DrawGlyphFitted(g, _filled, glyph, target, Color.White, 46, Math.Max(0.8f, 0.9f * s));
        }

        private static void DrawFolder(Graphics g, int size)
        {
            RectangleF target = new RectangleF(size * 0.06f, size * 0.10f, size * 0.88f, size * 0.80f);
            using (GraphicsPath glyph = CreateFittedGlyph(_filled, FillFolder, target))
            {
                if (glyph == null) return;

                using (GraphicsPath shadow = (GraphicsPath)glyph.Clone())
                using (Matrix shift = new Matrix())
                using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(46, 120, 53, 15)))
                {
                    shift.Translate(0, Math.Max(1f, size * 0.045f));
                    shadow.Transform(shift);
                    g.FillPath(shadowBrush, shadow);
                }

                RectangleF bounds = glyph.GetBounds();
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                        Color.FromArgb(253, 224, 71), Color.FromArgb(245, 158, 11), 90f))
                    {
                        fill.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(fill, glyph);
                    }
                }

                // A thin warm outline keeps the folder crisp on white backgrounds.
                using (Pen outline = new Pen(Color.FromArgb(90, 180, 83, 9), Math.Max(0.8f, size * 0.035f)))
                {
                    g.DrawPath(outline, glyph);
                }
            }
        }

        /// <summary>Returns a fitted glyph path whose bounds were transformed into target.</summary>
        private static GraphicsPath CreateFittedGlyph(FontFamily family, int glyphCode, RectangleF target)
        {
            if (family == null) return null;
            GraphicsPath glyph = new GraphicsPath();
            using (StringFormat format = new StringFormat(StringFormat.GenericTypographic))
            {
                format.FormatFlags |= StringFormatFlags.NoClip;
                glyph.AddString(((char)glyphCode).ToString(), family, (int)FontStyle.Regular, 256f, new PointF(0, 0), format);
            }
            RectangleF bounds = glyph.GetBounds();
            if (bounds.Width <= 0f || bounds.Height <= 0f)
            {
                glyph.Dispose();
                return null;
            }
            float scale = Math.Min(target.Width / bounds.Width, target.Height / bounds.Height);
            float offsetX = target.X + (target.Width - bounds.Width * scale) / 2f - bounds.X * scale;
            float offsetY = target.Y + (target.Height - bounds.Height * scale) / 2f - bounds.Y * scale;
            using (Matrix matrix = new Matrix())
            {
                matrix.Translate(offsetX, offsetY);
                matrix.Scale(scale, scale);
                glyph.Transform(matrix);
            }
            return glyph;
        }

        private static void DrawGlyphFitted(Graphics g, FontFamily family, int glyphCode, RectangleF target, Color color, int shadowAlpha, float shadowOffsetY)
        {
            using (GraphicsPath glyph = CreateFittedGlyph(family, glyphCode, target))
            {
                if (glyph == null) return;
                if (shadowAlpha > 0)
                {
                    using (GraphicsPath shadow = (GraphicsPath)glyph.Clone())
                    using (Matrix shift = new Matrix())
                    using (SolidBrush shadowBrush = new SolidBrush(Color.FromArgb(shadowAlpha, 15, 23, 42)))
                    {
                        shift.Translate(0, shadowOffsetY);
                        shadow.Transform(shift);
                        g.FillPath(shadowBrush, shadow);
                    }
                }
                using (SolidBrush brush = new SolidBrush(color))
                {
                    g.FillPath(brush, glyph);
                }
            }
        }

        private static Bitmap NewCanvas(int size)
        {
            return new Bitmap(size, size, PixelFormat.Format32bppArgb);
        }

        private static Graphics BeginGraphics(Bitmap bitmap)
        {
            Graphics g = Graphics.FromImage(bitmap);
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            return g;
        }

        public static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float diameter = radius * 2f;
            if (diameter > rect.Width) diameter = rect.Width;
            if (diameter > rect.Height) diameter = rect.Height;
            if (diameter <= 0f)
            {
                path.AddRectangle(rect);
                return path;
            }
            RectangleF arc = new RectangleF(rect.Location, new SizeF(diameter, diameter));
            path.AddArc(arc, 180f, 90f);
            arc.X = rect.Right - diameter;
            path.AddArc(arc, 270f, 90f);
            arc.Y = rect.Bottom - diameter;
            path.AddArc(arc, 0f, 90f);
            arc.X = rect.Left;
            path.AddArc(arc, 90f, 90f);
            path.CloseFigure();
            return path;
        }
    }
}
