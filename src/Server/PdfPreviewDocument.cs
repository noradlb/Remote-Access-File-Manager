using System;
using System.Drawing;
using System.IO;

#if RFM_WINRT_PDF
using Windows.Data.Pdf;
using Windows.Storage.Streams;
#endif

namespace RemoteFileManager.Server
{
    /// <summary>
    /// Renders PDF pages to bitmaps entirely in memory. On Windows 10/11 it uses the
    /// built-in Windows.Data.Pdf engine, so no external viewer or temporary file is used.
    /// On older systems (or if built without the WinRT PDF metadata) loading throws
    /// NotSupportedException and the UI shows a clear message instead.
    /// </summary>
    internal sealed class PdfPreviewDocument : IDisposable
    {
#if RFM_WINRT_PDF
        private readonly PdfDocument _document;
        private readonly InMemoryRandomAccessStream _stream;
        private bool _disposed;

        private PdfPreviewDocument(PdfDocument document, InMemoryRandomAccessStream stream)
        {
            _document = document;
            _stream = stream;
        }

        public int PageCount
        {
            get { return (int)_document.PageCount; }
        }

        public static PdfPreviewDocument Load(byte[] data)
        {
            if (data == null || data.Length == 0) throw new InvalidDataException("Empty PDF data.");
            InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream();
            try
            {
                // Do not dispose this wrapper: disposing it would close the underlying
                // WinRT stream, which must stay open for the loaded document.
                Stream writer = stream.AsStreamForWrite();
                writer.Write(data, 0, data.Length);
                writer.Flush();
                stream.Seek(0);
                PdfDocument document = PdfDocument.LoadFromStreamAsync(stream).AsTask().GetAwaiter().GetResult();
                return new PdfPreviewDocument(document, stream);
            }
            catch
            {
                try { stream.Dispose(); } catch { }
                throw;
            }
        }

        public Bitmap RenderPage(int pageIndex, int maxDimension)
        {
            if (_disposed) throw new ObjectDisposedException("PdfPreviewDocument");
            if (pageIndex < 0 || pageIndex >= PageCount) throw new ArgumentOutOfRangeException("pageIndex");
            if (maxDimension < 64) maxDimension = 64;

            using (PdfPage page = _document.GetPage((uint)pageIndex))
            {
                Windows.Foundation.Size size = page.Size;
                double width = size.Width;
                double height = size.Height;
                if (width <= 0 || height <= 0) throw new InvalidDataException("Invalid PDF page size.");

                double scale = maxDimension / Math.Max(width, height);
                if (scale > 3.0) scale = 3.0;
                if (scale < 0.05) scale = 0.05;
                uint pixelWidth = (uint)Math.Max(1, Math.Round(width * scale));
                uint pixelHeight = (uint)Math.Max(1, Math.Round(height * scale));

                PdfPageRenderOptions options = new PdfPageRenderOptions();
                options.DestinationWidth = pixelWidth;
                options.DestinationHeight = pixelHeight;

                using (InMemoryRandomAccessStream output = new InMemoryRandomAccessStream())
                {
                    page.RenderToStreamAsync(output, options).AsTask().GetAwaiter().GetResult();
                    output.Seek(0);
                    using (Stream reader = output.AsStreamForRead())
                    using (MemoryStream ms = new MemoryStream())
                    {
                        reader.CopyTo(ms);
                        ms.Position = 0;
                        using (Image image = Image.FromStream(ms))
                        {
                            return new Bitmap(image);
                        }
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _stream.Dispose(); } catch { }
        }
#else
        public int PageCount
        {
            get { return 0; }
        }

        public static PdfPreviewDocument Load(byte[] data)
        {
            throw new NotSupportedException(
                "معاينة PDF غير متاحة على هذا النظام. تتطلب معاينة PDF نظام Windows 10 أو أحدث.");
        }

        public Bitmap RenderPage(int pageIndex, int maxDimension)
        {
            throw new NotSupportedException("معاينة PDF غير متاحة على هذا النظام.");
        }

        public void Dispose()
        {
        }
#endif
    }
}
