using System;
using System.Drawing;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>
    /// Dark, read-only file preview dialog for text, images and PDF files. Content is
    /// decoded entirely in memory; nothing is executed, written to disk or opened in
    /// an external application.
    /// </summary>
    internal sealed class FilePreviewDialog : Form
    {
        private const int PdfRenderMaxDimension = 1600;
        private static readonly Color ImageBackground = Color.FromArgb(5, 10, 20);
        private static readonly Color ErrorColor = Color.FromArgb(252, 165, 165);
        private static readonly Color NoticeColor = Color.FromArgb(253, 230, 138);

        private readonly FilePreviewContent _content;
        private readonly string _fileName;
        private readonly string _fullPath;
        private readonly Bitmap _badge;

        private Panel _textHost;
        private RichTextBox _textBox;
        private Panel _imageScroll;
        private PictureBox _picture;
        private Label _messageLabel;
        private Label _infoLabel;
        private DarkButton _btnZoom;
        private DarkButton _btnPrev;
        private DarkButton _btnNext;
        private DarkButton _btnClose;

        private Bitmap _currentBitmap;
        private PdfPreviewDocument _pdfDoc;
        private int _pdfPageCount;
        private int _pdfPage;
        private bool _pdfBusy;
        private bool _pdfLoading;
        private bool _actualSize;
        private bool _closed;
        private bool _resourcesDisposed;
        private int _renderVersion;

        public static void ShowPreview(IWin32Window owner, FilePreviewContent content, string fileName, string fullPath)
        {
            if (content == null) throw new ArgumentNullException("content");
            using (FilePreviewDialog dialog = new FilePreviewDialog(content, fileName, fullPath, owner))
            {
                dialog.ShowDialog(owner);
            }
        }

        private FilePreviewDialog(FilePreviewContent content, string fileName, string fullPath, IWin32Window owner)
        {
            _content = content;
            _fileName = string.IsNullOrEmpty(fileName) ? "ملف" : fileName;
            _fullPath = fullPath ?? string.Empty;

            Text = "معاينة آمنة - " + _fileName;
            Font = new Font("Segoe UI", 10F);
            BackColor = UiTheme.Card;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = false;

            Rectangle area = Screen.PrimaryScreen != null
                ? Screen.PrimaryScreen.WorkingArea
                : new Rectangle(0, 0, 1280, 800);
            Control ownerControl = owner as Control;
            if (ownerControl != null && ownerControl.IsHandleCreated)
            {
                area = Screen.FromControl(ownerControl).WorkingArea;
            }
            int width = Math.Min(1040, Math.Max(760, area.Width - 80));
            int height = Math.Min(730, Math.Max(540, area.Height - 80));
            ClientSize = new Size(width, height);

            // Header badge depends on the content kind.
            string iconKey;
            Color badgeTop;
            Color badgeBottom;
            switch (_content.Kind)
            {
                case PreviewKind.Image:
                    iconKey = "image";
                    badgeTop = Color.FromArgb(52, 211, 153);
                    badgeBottom = Color.FromArgb(5, 150, 105);
                    break;
                case PreviewKind.Pdf:
                    iconKey = "pdf";
                    badgeTop = Color.FromArgb(251, 113, 133);
                    badgeBottom = Color.FromArgb(225, 29, 72);
                    break;
                case PreviewKind.Text:
                    iconKey = "document";
                    badgeTop = Color.FromArgb(59, 130, 246);
                    badgeBottom = Color.FromArgb(29, 78, 216);
                    break;
                default:
                    iconKey = "eye";
                    badgeTop = Color.FromArgb(148, 163, 184);
                    badgeBottom = Color.FromArgb(71, 85, 105);
                    break;
            }
            _badge = IconFactory.CreateBadge(iconKey, badgeTop, badgeBottom, 46);

            DarkCardPanel root = UiTheme.CreateCard(UiTheme.Card, UiTheme.Card, UiTheme.Border, 18, 1);
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(20, 16, 20, 16);
            root.Margin = new Padding(0);
            Controls.Add(root);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.RightToLeft = RightToLeft.No;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            layout.BackColor = UiTheme.Card;
            layout.Margin = new Padding(0);
            layout.Padding = new Padding(0);
            root.Controls.Add(layout);

            // ---- Header ---------------------------------------------------------
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.RightToLeft = RightToLeft.No;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58F));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            header.BackColor = UiTheme.Card;
            header.Margin = new Padding(0);

            TableLayoutPanel titleStack = new TableLayoutPanel();
            titleStack.Dock = DockStyle.Fill;
            titleStack.RightToLeft = RightToLeft.No;
            titleStack.ColumnCount = 1;
            titleStack.RowCount = 2;
            titleStack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            titleStack.RowStyles.Add(new RowStyle(SizeType.Percent, 56F));
            titleStack.RowStyles.Add(new RowStyle(SizeType.Percent, 44F));
            titleStack.BackColor = UiTheme.Card;
            titleStack.Margin = new Padding(0);
            titleStack.Padding = new Padding(0, 2, 0, 0);

            Label titleLabel = UiTheme.RtlLabel(_fileName, 14F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.AutoEllipsis = true;
            titleLabel.Margin = new Padding(0);
            titleLabel.UseMnemonic = false;

            string kindText = _content.IsMessage ? PreviewLoader.DescribeKind(_content.Kind) : _content.KindLabel;
            Label subtitleLabel = UiTheme.RtlLabel("معاينة آمنة  •  " + kindText + "  •  " + _fullPath,
                9.25F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, false);
            subtitleLabel.Dock = DockStyle.Fill;
            subtitleLabel.AutoEllipsis = true;
            subtitleLabel.Margin = new Padding(0);
            subtitleLabel.UseMnemonic = false;

            titleStack.Controls.Add(titleLabel, 0, 0);
            titleStack.Controls.Add(subtitleLabel, 0, 1);

            PictureBox badgeBox = new PictureBox();
            badgeBox.Image = _badge;
            badgeBox.SizeMode = PictureBoxSizeMode.Zoom;
            badgeBox.BackColor = UiTheme.Card;
            badgeBox.Dock = DockStyle.Fill;
            badgeBox.Margin = new Padding(10, 4, 0, 6);
            badgeBox.TabStop = false;

            header.Controls.Add(titleStack, 0, 0);
            header.Controls.Add(badgeBox, 1, 0);
            layout.Controls.Add(header, 0, 0);

            MouseEventHandler beginDrag = delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) NativeMethods.BeginWindowDrag(Handle);
            };
            header.MouseDown += beginDrag;
            titleStack.MouseDown += beginDrag;
            titleLabel.MouseDown += beginDrag;
            subtitleLabel.MouseDown += beginDrag;
            badgeBox.MouseDown += beginDrag;

            // ---- Content card ---------------------------------------------------
            DarkCardPanel viewCard = UiTheme.CreateCard(UiTheme.Field, UiTheme.Field, UiTheme.BorderSoft, 14, 1);
            viewCard.Dock = DockStyle.Fill;
            viewCard.Margin = new Padding(0, 0, 0, 6);
            viewCard.Padding = new Padding(0);
            layout.Controls.Add(viewCard, 0, 1);

            Panel contentHost = new Panel();
            contentHost.Dock = DockStyle.Fill;
            contentHost.BackColor = UiTheme.Field;
            contentHost.Margin = new Padding(0);
            viewCard.Controls.Add(contentHost);

            // Text view
            _textHost = new Panel();
            _textHost.Dock = DockStyle.Fill;
            _textHost.BackColor = UiTheme.Field;
            _textHost.Padding = new Padding(12, 10, 12, 10);
            _textHost.Margin = new Padding(0);
            _textHost.Visible = false;

            _textBox = new RichTextBox();
            _textBox.Dock = DockStyle.Fill;
            _textBox.ReadOnly = true;
            _textBox.BorderStyle = BorderStyle.None;
            _textBox.BackColor = UiTheme.Field;
            _textBox.ForeColor = Color.FromArgb(219, 230, 245);
            _textBox.Font = new Font("Consolas", 10.5F, FontStyle.Regular);
            _textBox.DetectUrls = false;
            _textBox.WordWrap = false;
            _textBox.ScrollBars = RichTextBoxScrollBars.Both;
            _textBox.Margin = new Padding(0);
            _textBox.HideSelection = false;
            _textHost.Controls.Add(_textBox);
            contentHost.Controls.Add(_textHost);

            // Image / PDF view
            _imageScroll = new Panel();
            _imageScroll.Dock = DockStyle.Fill;
            _imageScroll.BackColor = ImageBackground;
            _imageScroll.AutoScroll = false;
            _imageScroll.Margin = new Padding(0);
            _imageScroll.Visible = false;

            _picture = new PictureBox();
            _picture.Dock = DockStyle.Fill;
            _picture.SizeMode = PictureBoxSizeMode.Zoom;
            _picture.BackColor = ImageBackground;
            _picture.Margin = new Padding(0);
            _picture.TabStop = false;
            _picture.DoubleClick += delegate { ToggleZoom(); };
            _imageScroll.Controls.Add(_picture);
            contentHost.Controls.Add(_imageScroll);

            // Message view
            _messageLabel = UiTheme.CenteredLabel(string.Empty, 11F, FontStyle.Regular, UiTheme.TextSoft, UiTheme.Field, false);
            _messageLabel.Dock = DockStyle.Fill;
            _messageLabel.TextAlign = ContentAlignment.MiddleCenter;
            _messageLabel.Padding = new Padding(36, 24, 36, 24);
            _messageLabel.Margin = new Padding(0);
            _messageLabel.Visible = false;
            contentHost.Controls.Add(_messageLabel);

            // ---- Footer ---------------------------------------------------------
            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.RightToLeft = RightToLeft.No;
            footer.ColumnCount = 2;
            footer.RowCount = 1;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            footer.BackColor = UiTheme.Card;
            footer.Margin = new Padding(0);

            _infoLabel = UiTheme.RtlLabel(string.Empty, 9.25F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, false);
            _infoLabel.Dock = DockStyle.Fill;
            _infoLabel.AutoEllipsis = true;
            _infoLabel.Margin = new Padding(0, 0, 10, 0);
            footer.Controls.Add(_infoLabel, 0, 0);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.AutoSize = true;
            buttons.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
            buttons.BackColor = UiTheme.Card;
            buttons.Margin = new Padding(0);
            buttons.Padding = new Padding(0);
            buttons.Anchor = AnchorStyles.Right;
            footer.Controls.Add(buttons, 1, 0);

            _btnZoom = UiTheme.CreateDarkButton("الحجم الفعلي", "zoom", UiTheme.Cyan);
            _btnZoom.Font = new Font("Segoe UI", 9.25F, FontStyle.Bold);
            _btnZoom.Size = new Size(146, 38);
            _btnZoom.Margin = new Padding(0, 0, 8, 0);
            _btnZoom.Visible = false;
            _btnZoom.Click += delegate { ToggleZoom(); };
            buttons.Controls.Add(_btnZoom);

            _btnPrev = UiTheme.CreateDarkButton("السابق", "chevronright", UiTheme.TextSoft);
            _btnPrev.Font = new Font("Segoe UI", 9.25F, FontStyle.Bold);
            _btnPrev.Size = new Size(106, 38);
            _btnPrev.Margin = new Padding(0, 0, 6, 0);
            _btnPrev.Visible = false;
            _btnPrev.Click += delegate { RenderPdfPage(_pdfPage - 1); };
            buttons.Controls.Add(_btnPrev);

            _btnNext = UiTheme.CreateDarkButton("التالي", "chevronleft", UiTheme.TextSoft);
            _btnNext.Font = new Font("Segoe UI", 9.25F, FontStyle.Bold);
            _btnNext.Size = new Size(106, 38);
            _btnNext.Margin = new Padding(0, 0, 8, 0);
            _btnNext.Visible = false;
            _btnNext.Click += delegate { RenderPdfPage(_pdfPage + 1); };
            buttons.Controls.Add(_btnNext);

            _btnClose = UiTheme.CreateDarkButton("إغلاق", "dismiss", Color.FromArgb(248, 113, 113));
            _btnClose.Font = new Font("Segoe UI", 9.25F, FontStyle.Bold);
            _btnClose.Size = new Size(108, 38);
            _btnClose.Margin = new Padding(0);
            _btnClose.DialogResult = DialogResult.Cancel;
            _btnClose.Click += delegate { Close(); };
            buttons.Controls.Add(_btnClose);

            layout.Controls.Add(footer, 0, 2);

            CancelButton = _btnClose;
            ConfigureContent();

            Resize += delegate { UiChrome.ApplyRoundedRegion(this, 18); };
            Shown += delegate
            {
                UiChrome.ApplyRoundedRegion(this, 18);
                if (_content.Kind == PreviewKind.Pdf && !_content.IsMessage)
                {
                    BeginLoadPdf();
                }
                else if (_textHost.Visible)
                {
                    _textBox.Focus();
                    _textBox.Select(0, 0);
                }
            };
            FormClosed += delegate { OnDialogClosed(); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ClassStyle |= 0x20000; // CS_DROPSHADOW
                return cp;
            }
        }

        private void ConfigureContent()
        {
            if (_content.IsMessage)
            {
                ShowMessageOnly(_content.Message, _content.MessageIsError);
                _infoLabel.Text = "معاينة آمنة  •  للعرض فقط دون تشغيل أو فتح خارجي";
                _infoLabel.ForeColor = _content.MessageIsError ? NoticeColor : UiTheme.Muted;
                return;
            }

            if (_content.Kind == PreviewKind.Text)
            {
                _textHost.Visible = true;
                _textHost.BringToFront();
                bool mostlyArabic = MostlyArabic(_content.Text);
                _textBox.RightToLeft = mostlyArabic ? RightToLeft.Yes : RightToLeft.No;
                _textBox.WordWrap = mostlyArabic;
                _textBox.ScrollBars = mostlyArabic ? RichTextBoxScrollBars.Vertical : RichTextBoxScrollBars.Both;
                _textBox.Text = _content.Text ?? string.Empty;

                string info = "نص  •  الترميز: " + _content.EncodingName + "  •  الحجم: " + PreviewLoader.FormatSize(_content.TotalSize);
                if (_content.Truncated)
                {
                    info += "  •  تم عرض أول " + PreviewLoader.FormatSize(_content.DisplayedBytes) + " من " + PreviewLoader.FormatSize(_content.TotalSize);
                    _infoLabel.ForeColor = NoticeColor;
                }
                else
                {
                    _infoLabel.ForeColor = UiTheme.Muted;
                }
                _infoLabel.Text = info;
                return;
            }

            if (_content.Kind == PreviewKind.Image)
            {
                _currentBitmap = _content.Image;
                _content.Image = null;
                _picture.Image = _currentBitmap;
                _imageScroll.Visible = true;
                _imageScroll.BringToFront();
                _btnZoom.Visible = true;
                _btnZoom.Enabled = true;
                ApplyZoomMode(false);
                _infoLabel.ForeColor = UiTheme.Muted;
                _infoLabel.Text = "صورة  •  " +
                    _currentBitmap.Width.ToString(CultureInfo.InvariantCulture) + " × " +
                    _currentBitmap.Height.ToString(CultureInfo.InvariantCulture) + " بكسل  •  " +
                    PreviewLoader.FormatSize(_content.TotalSize);
                return;
            }

            if (_content.Kind == PreviewKind.Pdf)
            {
                _messageLabel.Text = "جارٍ تجهيز معاينة PDF...";
                _messageLabel.ForeColor = UiTheme.TextSoft;
                _messageLabel.Visible = true;
                _messageLabel.BringToFront();
                _btnZoom.Visible = true;
                _btnZoom.Enabled = false;
                _btnPrev.Visible = true;
                _btnNext.Visible = true;
                _btnPrev.Enabled = false;
                _btnNext.Enabled = false;
                _infoLabel.ForeColor = UiTheme.Muted;
                _infoLabel.Text = "PDF  •  " + PreviewLoader.FormatSize(_content.TotalSize) + "  •  جارٍ التحميل...";
            }
        }

        private void ShowMessageOnly(string message, bool isError)
        {
            _messageLabel.Text = message ?? string.Empty;
            _messageLabel.ForeColor = isError ? ErrorColor : UiTheme.TextSoft;
            _messageLabel.Visible = true;
            _messageLabel.BringToFront();
            _textHost.Visible = false;
            _imageScroll.Visible = false;
            _btnZoom.Visible = false;
            _btnPrev.Visible = false;
            _btnNext.Visible = false;
        }

        private static bool MostlyArabic(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            int arabic = 0;
            int latin = 0;
            int limit = Math.Min(text.Length, 20000);
            for (int i = 0; i < limit; i++)
            {
                char c = text[i];
                if (c >= '\u0600' && c <= '\u06FF') arabic++;
                else if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) latin++;
            }
            return arabic > 10 && arabic * 2 >= latin;
        }

        // ---- Zoom ---------------------------------------------------------------

        private void ToggleZoom()
        {
            if (!_btnZoom.Visible || !_btnZoom.Enabled || _currentBitmap == null) return;
            ApplyZoomMode(!_actualSize);
        }

        private void ApplyZoomMode(bool actualSize)
        {
            _actualSize = actualSize;
            if (_currentBitmap == null) return;
            if (actualSize)
            {
                _imageScroll.AutoScroll = false;
                _picture.Dock = DockStyle.None;
                _picture.SizeMode = PictureBoxSizeMode.AutoSize;
                _picture.Location = new Point(0, 0);
                _imageScroll.AutoScroll = true;
                _btnZoom.Text = "ملاءمة";
                _btnZoom.Image = IconFactory.GetMonochromeToolIcon("fit", UiTheme.Cyan);
            }
            else
            {
                _imageScroll.AutoScroll = false;
                try { _imageScroll.AutoScrollPosition = new Point(0, 0); } catch { }
                _picture.AutoSize = false;
                _picture.Dock = DockStyle.Fill;
                _picture.SizeMode = PictureBoxSizeMode.Zoom;
                _btnZoom.Text = "الحجم الفعلي";
                _btnZoom.Image = IconFactory.GetMonochromeToolIcon("zoom", UiTheme.Cyan);
            }
            _btnZoom.Invalidate();
        }

        // ---- PDF ----------------------------------------------------------------

        private void BeginLoadPdf()
        {
            byte[] bytes = _content.PdfBytes;
            if (bytes == null || bytes.Length == 0)
            {
                ShowPdfFailure("ملف PDF فارغ.", true);
                return;
            }
            _pdfBusy = true;
            _pdfLoading = true;
            _renderVersion++;
            int version = _renderVersion;
            UpdatePdfButtons();
            _infoLabel.Text = "PDF  •  " + PreviewLoader.FormatSize(_content.TotalSize) + "  •  جارٍ التحميل...";

            Task.Run(delegate
            {
                PdfPreviewDocument document = null;
                Bitmap firstPage = null;
                string error = null;
                try
                {
                    document = PdfPreviewDocument.Load(bytes);
                    if (document.PageCount <= 0)
                    {
                        error = "ملف PDF لا يحتوي على صفحات.";
                    }
                    else
                    {
                        firstPage = document.RenderPage(0, PdfRenderMaxDimension);
                    }
                }
                catch (NotSupportedException ex)
                {
                    error = ex.Message;
                    if (document != null) { document.Dispose(); document = null; }
                }
                catch (Exception)
                {
                    error = "تعذر عرض ملف PDF. قد يكون الملف تالفًا أو محميًا بكلمة مرور.";
                    if (document != null) { document.Dispose(); document = null; }
                }

                try
                {
                    if (_closed || IsDisposed || version != _renderVersion)
                    {
                        if (firstPage != null) firstPage.Dispose();
                        if (document != null) document.Dispose();
                        return;
                    }
                    BeginInvoke((Action)delegate
                    {
                        _pdfBusy = false;
                        _pdfLoading = false;
                        if (_closed || IsDisposed || version != _renderVersion)
                        {
                            if (firstPage != null) firstPage.Dispose();
                            if (document != null) document.Dispose();
                            DisposePdfDocument();
                            return;
                        }
                        if (error != null)
                        {
                            if (firstPage != null) firstPage.Dispose();
                            if (document != null) document.Dispose();
                            ShowPdfFailure(error, false);
                            return;
                        }
                        _pdfDoc = document;
                        _pdfPageCount = document.PageCount;
                        _pdfPage = 0;
                        _btnZoom.Enabled = true;
                        ShowPdfBitmap(firstPage);
                        UpdatePdfInfo();
                        UpdatePdfButtons();
                    });
                }
                catch (Exception)
                {
                    if (firstPage != null) firstPage.Dispose();
                    if (document != null) document.Dispose();
                }
            });
        }

        private void RenderPdfPage(int pageIndex)
        {
            if (_pdfDoc == null || _pdfBusy || pageIndex < 0 || pageIndex >= _pdfPageCount) return;
            PdfPreviewDocument document = _pdfDoc;
            int target = pageIndex;
            _pdfBusy = true;
            _renderVersion++;
            int version = _renderVersion;
            UpdatePdfButtons();
            _messageLabel.Text = "جارٍ عرض الصفحة " + (target + 1).ToString(CultureInfo.InvariantCulture) + "...";
            _messageLabel.ForeColor = UiTheme.TextSoft;
            _messageLabel.Visible = true;
            _messageLabel.BringToFront();
            _imageScroll.Visible = false;

            Task.Run(delegate
            {
                Bitmap bitmap = null;
                string error = null;
                try
                {
                    bitmap = document.RenderPage(target, PdfRenderMaxDimension);
                }
                catch (Exception)
                {
                    error = "تعذر عرض صفحة PDF المطلوبة.";
                }

                try
                {
                    if (_closed || IsDisposed || version != _renderVersion)
                    {
                        if (bitmap != null) bitmap.Dispose();
                        if (_closed || IsDisposed) DisposePdfDocument();
                        return;
                    }
                    BeginInvoke((Action)delegate
                    {
                        _pdfBusy = false;
                        if (_closed || IsDisposed || version != _renderVersion)
                        {
                            if (bitmap != null) bitmap.Dispose();
                            if (_closed || IsDisposed) DisposePdfDocument();
                            return;
                        }
                        if (error != null)
                        {
                            if (bitmap != null) bitmap.Dispose();
                            ShowPdfFailure(error, true);
                            return;
                        }
                        _pdfPage = target;
                        ShowPdfBitmap(bitmap);
                        UpdatePdfInfo();
                        UpdatePdfButtons();
                    });
                }
                catch (Exception)
                {
                    if (bitmap != null) bitmap.Dispose();
                }
            });
        }

        private void ShowPdfBitmap(Bitmap bitmap)
        {
            Bitmap old = _currentBitmap;
            _currentBitmap = bitmap;
            _picture.Image = _currentBitmap;
            if (old != null) old.Dispose();
            _messageLabel.Visible = false;
            _imageScroll.Visible = true;
            _imageScroll.BringToFront();
            _textHost.Visible = false;
            ApplyZoomMode(_actualSize);
            _btnZoom.Enabled = true;
        }

        private void UpdatePdfInfo()
        {
            _infoLabel.ForeColor = UiTheme.Muted;
            _infoLabel.Text = "PDF  •  صفحة " + (_pdfPage + 1).ToString(CultureInfo.InvariantCulture) +
                " من " + _pdfPageCount.ToString(CultureInfo.InvariantCulture) +
                "  •  " + PreviewLoader.FormatSize(_content.TotalSize);
        }

        private void UpdatePdfButtons()
        {
            bool ready = _pdfDoc != null && !_pdfBusy && !_pdfLoading;
            _btnPrev.Enabled = ready && _pdfPage > 0;
            _btnNext.Enabled = ready && _pdfPage < _pdfPageCount - 1;
            _btnZoom.Enabled = _currentBitmap != null && !_pdfBusy && !_pdfLoading;
        }

        private void ShowPdfFailure(string message, bool keepButtons)
        {
            _pdfBusy = false;
            _pdfLoading = false;
            _messageLabel.Text = message ?? "تعذر عرض ملف PDF.";
            _messageLabel.ForeColor = ErrorColor;
            _messageLabel.Visible = true;
            _messageLabel.BringToFront();
            _imageScroll.Visible = false;
            _textHost.Visible = false;
            if (!keepButtons)
            {
                _btnZoom.Visible = false;
                _btnPrev.Visible = false;
                _btnNext.Visible = false;
            }
            else
            {
                _btnZoom.Enabled = false;
                UpdatePdfButtons();
            }
            _infoLabel.ForeColor = NoticeColor;
            _infoLabel.Text = "PDF  •  " + PreviewLoader.FormatSize(_content.TotalSize) + "  •  تعذرت المعاينة";
        }

        private void DisposePdfDocument()
        {
            PdfPreviewDocument doc = Interlocked.Exchange(ref _pdfDoc, null);
            if (doc != null)
            {
                try { doc.Dispose(); } catch { }
            }
        }

        private void OnDialogClosed()
        {
            _closed = true;
            _renderVersion++;
            ReleaseResources();
        }

        private void ReleaseResources()
        {
            if (_resourcesDisposed) return;
            _resourcesDisposed = true;
            if (_currentBitmap != null)
            {
                try { _picture.Image = null; } catch { }
                try { _currentBitmap.Dispose(); } catch { }
                _currentBitmap = null;
            }
            if (_content.Image != null)
            {
                try { _content.Image.Dispose(); } catch { }
                _content.Image = null;
            }
            if (_badge != null)
            {
                try { _badge.Dispose(); } catch { }
            }
            if (!_pdfBusy)
            {
                DisposePdfDocument();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _closed = true;
                _renderVersion++;
                ReleaseResources();
            }
            base.Dispose(disposing);
        }
    }
}
