using System;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>Dark rounded message / confirmation dialog built from our own themed controls.</summary>
    internal sealed class DarkMessageDialog : Form
    {
        private readonly string _title;
        private readonly string _message;
        private readonly DarkMessageKind _kind;
        private readonly DarkButton _primaryButton;
        private readonly DarkButton _secondaryButton;
        private readonly Bitmap _badge;

        public DialogResult Result { get; private set; }

        private DarkMessageDialog(string title, string message, DarkMessageKind kind)
        {
            _title = title ?? string.Empty;
            _message = message ?? string.Empty;
            _kind = kind;
            Result = DialogResult.Cancel;

            Text = _title;
            Font = new Font("Segoe UI", 10F);
            BackColor = UiTheme.Card;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = false;

            Font titleFont = new Font("Segoe UI", 13.5F, FontStyle.Bold);
            Font messageFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);
            int textWidth = 452;
            Size measured = TextRenderer.MeasureText(_message, messageFont, new Size(textWidth, 2000),
                TextFormatFlags.WordBreak | TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix);
            int messageHeight = Math.Max(30, measured.Height + 6);
            int clientWidth = 560;
            int clientHeight = 18 + 54 + messageHeight + 12 + 52 + 18;

            ClientSize = new Size(clientWidth, clientHeight);

            DarkCardPanel root = new DarkCardPanel();
            root.Dock = DockStyle.Fill;
            root.FillColor = UiTheme.Card;
            root.FillColor2 = UiTheme.Card;
            root.BorderColor = kind == DarkMessageKind.ConfirmDelete
                ? Color.FromArgb(110, 54, 68)
                : (kind == DarkMessageKind.ConfirmOpen ? Color.FromArgb(98, 76, 34) : UiTheme.Border);
            root.BorderThickness = 1;
            root.CornerRadius = 18;
            root.Padding = new Padding(24, 18, 24, 18);
            root.Margin = new Padding(0);
            Controls.Add(root);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.RightToLeft = RightToLeft.No;
            layout.ColumnCount = 1;
            layout.RowCount = 3;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.BackColor = UiTheme.Card;
            layout.Margin = new Padding(0);
            layout.Padding = new Padding(0);
            root.Controls.Add(layout);

            // Header: title (right) + colored icon badge (far right).
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.RightToLeft = RightToLeft.No;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 52F));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            header.BackColor = UiTheme.Card;
            header.Margin = new Padding(0);

            Label titleLabel = UiTheme.RtlLabel(_title, 13.5F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.AutoEllipsis = true;
            titleLabel.Margin = new Padding(0);

            PictureBox badgeBox = new PictureBox();
            _badge = CreateBadge(kind);
            badgeBox.Image = _badge;
            badgeBox.SizeMode = PictureBoxSizeMode.Zoom;
            badgeBox.BackColor = UiTheme.Card;
            badgeBox.Dock = DockStyle.Fill;
            badgeBox.Margin = new Padding(8, 3, 0, 5);
            badgeBox.TabStop = false;

            header.Controls.Add(titleLabel, 0, 0);
            header.Controls.Add(badgeBox, 1, 0);
            layout.Controls.Add(header, 0, 0);

            Label messageLabel = UiTheme.RtlLabel(_message, 10.5F, FontStyle.Regular, UiTheme.TextSoft, UiTheme.Card, false);
            messageLabel.Dock = DockStyle.Fill;
            messageLabel.AutoEllipsis = false;
            messageLabel.Margin = new Padding(2, 4, 2, 4);
            layout.Controls.Add(messageLabel, 0, 1);

            // Buttons.
            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.RightToLeft = RightToLeft.No;
            buttons.FlowDirection = FlowDirection.RightToLeft;
            buttons.WrapContents = false;
            buttons.BackColor = UiTheme.Card;
            buttons.Margin = new Padding(0);
            buttons.Padding = new Padding(0, 6, 0, 0);

            if (kind == DarkMessageKind.ConfirmDelete || kind == DarkMessageKind.ConfirmOpen)
            {
                if (kind == DarkMessageKind.ConfirmDelete)
                {
                    _primaryButton = UiTheme.CreateGradientButton("نعم، احذف", "delete",
                        Color.FromArgb(251, 113, 133), UiTheme.RoseDeep,
                        Color.FromArgb(253, 164, 175), Color.FromArgb(244, 63, 94),
                        Color.FromArgb(225, 29, 72), Color.FromArgb(190, 18, 60));
                    _primaryButton.Size = new Size(142, 40);
                }
                else
                {
                    _primaryButton = UiTheme.CreateGradientButton("تشغيل محليًا", "play",
                        Color.FromArgb(245, 158, 11), Color.FromArgb(217, 119, 6),
                        Color.FromArgb(251, 191, 36), Color.FromArgb(245, 158, 11),
                        Color.FromArgb(217, 119, 6), Color.FromArgb(180, 83, 9));
                    _primaryButton.Size = new Size(164, 40);
                }
                _primaryButton.Margin = new Padding(8, 0, 0, 0);
                _primaryButton.Click += delegate
                {
                    Result = DialogResult.Yes;
                    Close();
                };

                _secondaryButton = UiTheme.CreateDarkButton("إلغاء", "dismiss", Color.FromArgb(148, 163, 184));
                _secondaryButton.Size = new Size(116, 40);
                _secondaryButton.Margin = new Padding(0);
                _secondaryButton.Click += delegate
                {
                    Result = DialogResult.No;
                    Close();
                };
                buttons.Controls.Add(_primaryButton);
                buttons.Controls.Add(_secondaryButton);
                AcceptButton = _secondaryButton;
                CancelButton = _secondaryButton;
            }
            else
            {
                string okText = kind == DarkMessageKind.Error ? "حسنًا" : "موافق";
                _primaryButton = UiTheme.CreateGradientButton(okText, "check",
                    UiTheme.CyanDeep, UiTheme.BlueDeep, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                    Color.FromArgb(8, 145, 178), Color.FromArgb(29, 78, 216));
                _primaryButton.Size = new Size(136, 40);
                _primaryButton.Margin = new Padding(0);
                _primaryButton.Click += delegate
                {
                    Result = DialogResult.OK;
                    Close();
                };
                buttons.Controls.Add(_primaryButton);
                AcceptButton = _primaryButton;
                CancelButton = _primaryButton;
            }
            layout.Controls.Add(buttons, 0, 2);

            // Drag by the title area.
            MouseEventHandler beginDrag = delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left && WindowState == FormWindowState.Normal)
                {
                    NativeMethods.BeginWindowDrag(Handle);
                }
            };
            header.MouseDown += beginDrag;
            titleLabel.MouseDown += beginDrag;

            Resize += delegate { UiChrome.ApplyRoundedRegion(this, 18); };
            Shown += delegate
            {
                UiChrome.ApplyRoundedRegion(this, 18);
                if (_kind == DarkMessageKind.ConfirmDelete || _kind == DarkMessageKind.ConfirmOpen) _secondaryButton.Focus();
                else _primaryButton.Focus();
            };
        }

        private static Bitmap CreateBadge(DarkMessageKind kind)
        {
            if (kind == DarkMessageKind.ConfirmDelete)
            {
                return IconFactory.CreateBadge("delete", Color.FromArgb(251, 113, 133), UiTheme.RoseDeep, 44);
            }
            if (kind == DarkMessageKind.ConfirmOpen)
            {
                return IconFactory.CreateBadge("play", Color.FromArgb(251, 191, 36), Color.FromArgb(217, 119, 6), 44);
            }
            if (kind == DarkMessageKind.Error)
            {
                return IconFactory.CreateBadge("dismiss", Color.FromArgb(248, 113, 113), UiTheme.RedDeep, 44);
            }
            return IconFactory.CreateBadge("shield", UiTheme.EmeraldDeep, UiTheme.TealDeep, 44);
        }

        public static void ShowError(IWin32Window owner, string message)
        {
            using (DarkMessageDialog dialog = new DarkMessageDialog("مدير الملفات البعيد", message, DarkMessageKind.Error))
            {
                dialog.ShowDialog(owner);
            }
        }

        public static void ShowInfo(IWin32Window owner, string message, string title)
        {
            using (DarkMessageDialog dialog = new DarkMessageDialog(title, message, DarkMessageKind.Info))
            {
                dialog.ShowDialog(owner);
            }
        }

        public static bool ConfirmDelete(IWin32Window owner, string message)
        {
            using (DarkMessageDialog dialog = new DarkMessageDialog("تأكيد الحذف", message, DarkMessageKind.ConfirmDelete))
            {
                dialog.ShowDialog(owner);
                return dialog.Result == DialogResult.Yes;
            }
        }

        public static bool ConfirmLocalOpen(IWin32Window owner, string fileName)
        {
            string message = "سيتم تنزيل الملف التالي على جهاز الخادم المحلي ثم فتحه بالتطبيق الافتراضي عليه:\n\n" +
                fileName + "\n\nقد يكون الملف تنفيذيًا أو سكربتًا. لا تفتحه إلا إذا كنت تثق بالمصدر.";
            using (DarkMessageDialog dialog = new DarkMessageDialog("تأكيد الفتح المحلي", message, DarkMessageKind.ConfirmOpen))
            {
                dialog.ShowDialog(owner);
                return dialog.Result == DialogResult.Yes;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _badge != null) _badge.Dispose();
            base.Dispose(disposing);
        }
    }

    internal enum DarkMessageKind
    {
        Info,
        Error,
        ConfirmDelete,
        ConfirmOpen
    }
}
