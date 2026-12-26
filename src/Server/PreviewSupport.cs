using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Text;

namespace RemoteFileManager.Server
{
    internal enum PreviewKind
    {
        Text,
        Image,
        Pdf,
        Other
    }

    /// <summary>Decoded, in-memory content ready to be shown by the preview dialog.</summary>
    internal sealed class FilePreviewContent
    {
        public PreviewKind Kind = PreviewKind.Text;
        public string Text = string.Empty;
        public string EncodingName = string.Empty;
        public Bitmap Image;
        public byte[] PdfBytes;
        public string Message = string.Empty;
        public bool IsMessage;
        public bool MessageIsError;
        public long TotalSize;
        public long DisplayedBytes;
        public bool Truncated;
        public string KindLabel = string.Empty;
    }

    /// <summary>
    /// Classifies files for safe preview, decodes text/images entirely in memory and
    /// enforces hard size limits. Nothing here executes, writes to disk or opens an
    /// external application.
    /// </summary>
    internal static class PreviewLoader
    {
        public const int MaxImagePixels = 24000000;
        public const int MaxImageDimension = 12000;

        private static readonly HashSet<string> TextExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".txt", ".text", ".log", ".md", ".markdown", ".csv", ".tsv", ".json", ".xml",
            ".ini", ".cfg", ".conf", ".config", ".yaml", ".yml", ".toml", ".properties", ".env",
            ".html", ".htm", ".css", ".scss", ".less", ".js", ".mjs", ".cjs", ".ts", ".tsx", ".jsx",
            ".py", ".pyw", ".cs", ".vb", ".c", ".h", ".cpp", ".hpp", ".cc", ".java", ".kt", ".go",
            ".rs", ".rb", ".php", ".pl", ".lua", ".r", ".sql", ".sh", ".bash", ".zsh",
            ".bat", ".cmd", ".ps1", ".psm1", ".psd1", ".vbs", ".reg", ".srt", ".vtt", ".nfo", ".tex",
            ".gitignore", ".gitattributes", ".editorconfig", ".out", ".err"
        };

        private static readonly HashSet<string> ImageExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".jpe", ".jfif", ".gif", ".bmp", ".dib", ".ico", ".tif", ".tiff"
        };

        public static PreviewKind Classify(string fileName)
        {
            string extension = Path.GetExtension(fileName ?? string.Empty) ?? string.Empty;
            if (extension.Length == 0) return PreviewKind.Text;
            if (ImageExtensions.Contains(extension)) return PreviewKind.Image;
            if (string.Equals(extension, ".pdf", StringComparison.OrdinalIgnoreCase)) return PreviewKind.Pdf;
            if (TextExtensions.Contains(extension)) return PreviewKind.Text;
            return PreviewKind.Other;
        }

        public static int MaxBytesFor(PreviewKind kind)
        {
            switch (kind)
            {
                case PreviewKind.Image: return ProtocolConstants.PreviewMaxImageBytes;
                case PreviewKind.Pdf: return ProtocolConstants.PreviewMaxPdfBytes;
                default: return ProtocolConstants.PreviewMaxTextBytes;
            }
        }

        public static string DescribeKind(PreviewKind kind)
        {
            switch (kind)
            {
                case PreviewKind.Text: return "ملف نصي";
                case PreviewKind.Image: return "صورة";
                case PreviewKind.Pdf: return "ملف PDF";
                default: return "ملف";
            }
        }

        public static FilePreviewContent BuildContent(string fileName, PreviewKind kind, RemotePreview preview)
        {
            if (preview == null) throw new ArgumentNullException("preview");

            if (kind == PreviewKind.Image)
            {
                if (preview.Truncated || preview.TotalSize > ProtocolConstants.PreviewMaxImageBytes)
                {
                    return BuildLimitMessage(PreviewKind.Image, preview.TotalSize, ProtocolConstants.PreviewMaxImageBytes);
                }
                if (preview.Data.Length == 0)
                {
                    return BuildMessage(PreviewKind.Image, "الملف فارغ ولا يحتوي على صورة.", false, preview.TotalSize);
                }
                Bitmap bitmap;
                string imageError;
                if (!TryDecodeImage(preview.Data, out bitmap, out imageError))
                {
                    return BuildMessage(PreviewKind.Image, imageError, true, preview.TotalSize);
                }
                FilePreviewContent imageContent = new FilePreviewContent();
                imageContent.Kind = PreviewKind.Image;
                imageContent.KindLabel = DescribeKind(PreviewKind.Image);
                imageContent.Image = bitmap;
                imageContent.TotalSize = preview.TotalSize;
                imageContent.DisplayedBytes = preview.Data.Length;
                imageContent.Truncated = false;
                return imageContent;
            }

            if (kind == PreviewKind.Pdf)
            {
                if (preview.Truncated || preview.TotalSize > ProtocolConstants.PreviewMaxPdfBytes)
                {
                    return BuildLimitMessage(PreviewKind.Pdf, preview.TotalSize, ProtocolConstants.PreviewMaxPdfBytes);
                }
                if (preview.Data.Length == 0)
                {
                    return BuildMessage(PreviewKind.Pdf, "الملف فارغ ولا يحتوي على صفحات PDF.", false, preview.TotalSize);
                }
                if (!HasPdfHeader(preview.Data))
                {
                    return BuildMessage(PreviewKind.Pdf, "الملف لا يبدو ملف PDF صالحًا.", true, preview.TotalSize);
                }
                FilePreviewContent pdfContent = new FilePreviewContent();
                pdfContent.Kind = PreviewKind.Pdf;
                pdfContent.KindLabel = DescribeKind(PreviewKind.Pdf);
                pdfContent.PdfBytes = preview.Data;
                pdfContent.TotalSize = preview.TotalSize;
                pdfContent.DisplayedBytes = preview.Data.Length;
                pdfContent.Truncated = false;
                return pdfContent;
            }

            // Text and "Other" (sniffed): only show content when it looks like text.
            string text;
            string encodingName;
            if (TryDecodeText(preview.Data, preview.Truncated, out text, out encodingName))
            {
                FilePreviewContent textContent = new FilePreviewContent();
                textContent.Kind = PreviewKind.Text;
                textContent.KindLabel = DescribeKind(PreviewKind.Text);
                textContent.Text = text;
                textContent.EncodingName = encodingName;
                textContent.TotalSize = preview.TotalSize;
                textContent.DisplayedBytes = preview.Data.Length;
                textContent.Truncated = preview.Truncated;
                return textContent;
            }

            return BuildMessage(PreviewKind.Other,
                "لا تتوفر معاينة آمنة لهذا النوع من الملفات.\n\nالمعاينة تدعم الملفات النصية والصور وملفات PDF فقط، ولا تشغّل الملفات ولا تفتحها خارجيًا.",
                false, preview.TotalSize);
        }

        public static FilePreviewContent BuildLimitMessage(PreviewKind kind, long totalSize, int limitBytes)
        {
            string what = kind == PreviewKind.Pdf ? "ملف PDF" : "الصورة";
            FilePreviewContent content = BuildMessage(kind,
                "حجم " + what + " أكبر من الحد الأقصى للمعاينة (" + FormatSize(limitBytes) + ").\n\n" +
                "حجم الملف: " + FormatSize(totalSize) + ".\n" +
                "يمكنك تنزيل الملف ثم فتحه محليًا على جهاز الخادم بدلًا من معاينته.",
                false, totalSize);
            return content;
        }

        private static FilePreviewContent BuildMessage(PreviewKind kind, string message, bool isError, long totalSize)
        {
            FilePreviewContent content = new FilePreviewContent();
            content.Kind = kind;
            content.KindLabel = DescribeKind(kind);
            content.IsMessage = true;
            content.Message = message ?? string.Empty;
            content.MessageIsError = isError;
            content.TotalSize = totalSize;
            return content;
        }

        // ---- Text ---------------------------------------------------------------

        public static bool TryDecodeText(byte[] data, bool truncated, out string text, out string encodingName)
        {
            text = string.Empty;
            encodingName = string.Empty;
            if (data == null) return false;
            if (data.Length == 0)
            {
                encodingName = "UTF-8";
                return true;
            }

            // Explicit byte-order marks.
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
            {
                string decoded = Encoding.UTF8.GetString(data, 3, data.Length - 3);
                if (HasTooManyControls(decoded)) return false;
                text = SanitizeText(decoded);
                encodingName = "UTF-8";
                return true;
            }
            if (data.Length >= 2 && data[0] == 0xFF && data[1] == 0xFE)
            {
                string decoded = Encoding.Unicode.GetString(data, 2, data.Length - 2);
                if (HasTooManyControls(decoded)) return false;
                text = SanitizeText(decoded);
                encodingName = "UTF-16 LE";
                return true;
            }
            if (data.Length >= 2 && data[0] == 0xFE && data[1] == 0xFF)
            {
                string decoded = Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
                if (HasTooManyControls(decoded)) return false;
                text = SanitizeText(decoded);
                encodingName = "UTF-16 BE";
                return true;
            }

            // A NUL byte without a UTF-16 BOM is a strong binary signal.
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] == 0) return false;
            }

            string utf8;
            if (TryDecodeUtf8(data, truncated, out utf8) && !HasTooManyControls(utf8))
            {
                text = SanitizeText(utf8);
                encodingName = "UTF-8";
                return true;
            }

            // Legacy single-byte encodings (including the system ANSI code page).
            string ansi = Encoding.Default.GetString(data);
            if (HasTooManyControls(ansi)) return false;
            text = SanitizeText(ansi);
            encodingName = "ANSI";
            return true;
        }

        private static bool TryDecodeUtf8(byte[] data, bool truncated, out string text)
        {
            UTF8Encoding strict = new UTF8Encoding(false, true);
            int length = data.Length;
            if (truncated)
            {
                // A multi-byte sequence may be cut at the preview limit; drop up to three
                // trailing bytes until the rest is valid UTF-8.
                for (int trim = 0; trim <= 3 && trim <= length; trim++)
                {
                    try
                    {
                        text = strict.GetString(data, 0, length - trim);
                        return true;
                    }
                    catch (DecoderFallbackException)
                    {
                        // Try a shorter tail.
                    }
                }
                text = string.Empty;
                return false;
            }
            try
            {
                text = strict.GetString(data);
                return true;
            }
            catch (DecoderFallbackException)
            {
                text = string.Empty;
                return false;
            }
        }

        private static bool HasTooManyControls(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int controls = 0;
            int visible = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\0') return true;
                if (!char.IsWhiteSpace(c)) visible++;
                if (c < 0x20)
                {
                    if (c != '\t' && c != '\n' && c != '\r' && c != '\f') controls++;
                }
                else if (c == 0x7F || (c >= 0x80 && c <= 0x9F))
                {
                    controls++;
                }
            }
            if (visible == 0) return false;
            return controls > 2 && controls * 50 > visible;
        }

        private static string SanitizeText(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            StringBuilder sb = new StringBuilder(text.Length);
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '\r' || c == '\n' || c == '\t' || c == '\f')
                {
                    sb.Append(c);
                }
                else if (c < 0x20 || c == 0x7F)
                {
                    sb.Append(' ');
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        // ---- Images -------------------------------------------------------------

        public static bool TryDecodeImage(byte[] data, out Bitmap bitmap, out string error)
        {
            bitmap = null;
            error = null;
            try
            {
                using (MemoryStream ms = new MemoryStream(data, false))
                using (Image source = Image.FromStream(ms, false, false))
                {
                    int width = source.Width;
                    int height = source.Height;
                    if (width <= 0 || height <= 0)
                    {
                        error = "تعذر قراءة أبعاد الصورة.";
                        return false;
                    }
                    if (width > MaxImageDimension || height > MaxImageDimension || (long)width * height > MaxImagePixels)
                    {
                        error = "أبعاد الصورة كبيرة جدًا للمعاينة (" +
                            width.ToString(CultureInfo.InvariantCulture) + " × " +
                            height.ToString(CultureInfo.InvariantCulture) + " بكسل).\n" +
                            "يمكنك تنزيل الصورة بدلًا من معاينتها.";
                        return false;
                    }

                    Bitmap copy = new Bitmap(width, height, PixelFormat.Format32bppPArgb);
                    try
                    {
                        copy.SetResolution(96f, 96f);
                        using (Graphics g = Graphics.FromImage(copy))
                        {
                            g.Clear(Color.Transparent);
                            g.CompositingMode = CompositingMode.SourceCopy;
                            g.InterpolationMode = InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = PixelOffsetMode.Half;
                            g.DrawImage(source, new Rectangle(0, 0, width, height), 0, 0, width, height, GraphicsUnit.Pixel);
                        }
                    }
                    catch
                    {
                        copy.Dispose();
                        throw;
                    }
                    bitmap = copy;
                    return true;
                }
            }
            catch (OutOfMemoryException)
            {
                error = "تعذر معاينة الصورة: الذاكرة غير كافية أو الملف تالف.";
                return false;
            }
            catch (Exception)
            {
                error = "تعذر معاينة الصورة: الملف ليس صورة صالحة أو أنه تالف.";
                return false;
            }
        }

        // ---- Helpers ------------------------------------------------------------

        private static bool HasPdfHeader(byte[] data)
        {
            int limit = Math.Min(data.Length - 4, 1024);
            for (int i = 0; i < limit; i++)
            {
                if (data[i] == (byte)'%' && data[i + 1] == (byte)'P' &&
                    data[i + 2] == (byte)'D' && data[i + 3] == (byte)'F' &&
                    data[i + 4] == (byte)'-')
                {
                    return true;
                }
            }
            return false;
        }

        public static string FormatSize(long bytes)
        {
            if (bytes < 0) bytes = 0;
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            double value = bytes / 1024.0;
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024.0 && unit < units.Length - 1)
            {
                value /= 1024.0;
                unit++;
            }
            string format = value >= 100.0 ? "0" : "0.0";
            return value.ToString(format, CultureInfo.InvariantCulture) + " " + units[unit];
        }
    }
}
