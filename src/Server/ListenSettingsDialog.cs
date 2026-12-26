using System;
using System.Drawing;
using System.Globalization;
using System.Net;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>
    /// Dark dialog for changing the address and port the server listens on.
    /// The actual restart and persistence are performed by the apply callback.
    /// </summary>
    internal sealed class ListenSettingsDialog : Form
    {
        private readonly DarkTextBox _addressBox;
        private readonly DarkTextBox _portBox;
        private readonly DarkCheckBox _syncCheck;
        private readonly Label _errorLabel;
        private readonly DarkButton _applyButton;
        private readonly DarkButton _cancelButton;

        public bool SyncBuilderPort { get; private set; }
        public Func<string, int, string> ApplyCallback { get; set; }

        public ListenSettingsDialog(string currentAddress, int currentPort, string[] suggestedAddresses,
            Func<string, int, string> applyCallback)
        {
            ApplyCallback = applyCallback;
            Text = "إعدادات استماع الخادم";
            Font = new Font("Segoe UI", 10F);
            BackColor = UiTheme.Card;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = false;
            ClientSize = new Size(600, 520);

            DarkCardPanel root = UiTheme.CreateCard(UiTheme.Card, UiTheme.Card, UiTheme.Border, 18, 1);
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(24, 16, 24, 16);
            Controls.Add(root);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.RightToLeft = RightToLeft.No;
            layout.ColumnCount = 1;
            layout.RowCount = 9;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 84F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.BackColor = UiTheme.Card;
            layout.Margin = new Padding(0);
            root.Controls.Add(layout);

            // Header.
            TableLayoutPanel header = new TableLayoutPanel();
            header.Dock = DockStyle.Fill;
            header.RightToLeft = RightToLeft.No;
            header.ColumnCount = 2;
            header.RowCount = 1;
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 50F));
            header.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            header.BackColor = UiTheme.Card;
            header.Margin = new Padding(0);

            Label titleLabel = UiTheme.RtlLabel("إعدادات استماع الخادم", 14F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            titleLabel.Dock = DockStyle.Fill;
            header.Controls.Add(titleLabel, 0, 0);

            PictureBox logo = new PictureBox();
            logo.Image = IconFactory.LogoImage;
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.BackColor = UiTheme.Card;
            logo.Dock = DockStyle.Fill;
            logo.Margin = new Padding(8, 2, 0, 2);
            logo.TabStop = false;
            header.Controls.Add(logo, 1, 0);
            layout.Controls.Add(header, 0, 0);

            // Listen address.
            Label addressCaption = UiTheme.RtlLabel("عنوان الاستماع (IP) — استخدم 0.0.0.0 للاستماع على كل العناوين المحلية",
                9.25F, FontStyle.Regular, Color.FromArgb(165, 180, 205), UiTheme.Card, false);
            addressCaption.Dock = DockStyle.Fill;
            addressCaption.Margin = new Padding(2, 0, 2, 2);
            layout.Controls.Add(addressCaption, 0, 1);

            _addressBox = CreateInput();
            _addressBox.MaxLength = 45;
            _addressBox.Text = currentAddress ?? "0.0.0.0";
            layout.Controls.Add(_addressBox, 0, 2);

            // Quick address chips.
            FlowLayoutPanel chips = new FlowLayoutPanel();
            chips.Dock = DockStyle.Fill;
            chips.RightToLeft = RightToLeft.No;
            chips.FlowDirection = FlowDirection.RightToLeft;
            chips.WrapContents = true;
            chips.BackColor = UiTheme.Card;
            chips.Margin = new Padding(0);
            chips.Padding = new Padding(0);
            layout.Controls.Add(chips, 0, 3);

            Label chipsCaption = UiTheme.RtlLabel("عناوين سريعة:", 9F, FontStyle.Regular, UiTheme.Dim, UiTheme.Card, true);
            chipsCaption.Margin = new Padding(0, 9, 4, 0);
            chips.Controls.Add(chipsCaption);

            string[] options = BuildAddressOptions(suggestedAddresses, currentAddress);
            for (int i = 0; i < options.Length; i++)
            {
                string chosen = options[i];
                DarkButton chip = UiTheme.CreateTintedButton(chosen, null,
                    Color.FromArgb(19, 38, 77), Color.FromArgb(27, 53, 104), Color.FromArgb(36, 69, 133),
                    Color.FromArgb(47, 79, 143), Color.FromArgb(191, 219, 254), Color.White);
                chip.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
                chip.CornerRadius = 14;
                chip.Height = 30;
                int textWidth = TextRenderer.MeasureText(chosen, chip.Font).Width;
                chip.Width = Math.Max(104, Math.Min(230, textWidth + 30));
                chip.Margin = new Padding(3, 5, 3, 5);
                chip.Click += delegate
                {
                    _addressBox.Text = chosen;
                    _errorLabel.Text = string.Empty;
                };
                chips.Controls.Add(chip);
            }

            // Port.
            Label portCaption = UiTheme.RtlLabel("منفذ استماع الخادم (Port)", 9.25F, FontStyle.Regular,
                Color.FromArgb(165, 180, 205), UiTheme.Card, false);
            portCaption.Dock = DockStyle.Fill;
            portCaption.Margin = new Padding(2, 0, 2, 2);
            layout.Controls.Add(portCaption, 0, 4);

            _portBox = CreateInput();
            _portBox.InputMode = DarkInputMode.Digits;
            _portBox.MaxLength = 5;
            _portBox.Text = currentPort.ToString(CultureInfo.InvariantCulture);
            layout.Controls.Add(_portBox, 0, 5);

            // Explanation.
            Label note = UiTheme.RtlLabel(
                "سيتم إعادة تشغيل الاستماع وقطع الأجهزة الحالية؛ أنشئ حزمة جديدة بالمنفذ الجديد. إذا أدخلت عنوان IP العام لجهازك فسيُستخدم عنوان اتصال في Builder بينما يستمع الخادم على 0.0.0.0 (يتطلب توجيه المنفذ TCP من الراوتر إلى هذا الجهاز).",
                9F, FontStyle.Regular, UiTheme.Muted, UiTheme.Card, false);
            note.Dock = DockStyle.Fill;
            note.Margin = new Padding(2, 4, 2, 2);
            layout.Controls.Add(note, 0, 6);

            // Sync option.
            _syncCheck = new DarkCheckBox();
            _syncCheck.Text = "مزامنة منفذ الاتصال في Builder مع منفذ الاستماع الجديد";
            _syncCheck.Checked = true;
            _syncCheck.Font = new Font("Segoe UI", 9.25F, FontStyle.Regular);
            _syncCheck.ForeColor = UiTheme.TextSoft;
            _syncCheck.BackColor = UiTheme.Card;
            _syncCheck.CheckedColor = UiTheme.BlueDeep;
            _syncCheck.BoxBackColor = UiTheme.Field;
            _syncCheck.BorderColor = Color.FromArgb(71, 85, 105);
            _syncCheck.Dock = DockStyle.Fill;
            _syncCheck.Margin = new Padding(0, 2, 0, 2);
            layout.Controls.Add(_syncCheck, 0, 7);

            // Error + buttons.
            TableLayoutPanel footer = new TableLayoutPanel();
            footer.Dock = DockStyle.Fill;
            footer.RightToLeft = RightToLeft.No;
            footer.ColumnCount = 1;
            footer.RowCount = 2;
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
            footer.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            footer.BackColor = UiTheme.Card;
            footer.Margin = new Padding(0);
            footer.Padding = new Padding(0);

            _errorLabel = UiTheme.RtlLabel(string.Empty, 9.25F, FontStyle.Regular, UiTheme.Red, UiTheme.Card, false);
            _errorLabel.Dock = DockStyle.Fill;
            _errorLabel.AutoEllipsis = false;
            _errorLabel.Margin = new Padding(2, 0, 0, 2);
            footer.Controls.Add(_errorLabel, 0, 0);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.RightToLeft = RightToLeft.No;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
            buttons.BackColor = UiTheme.Card;
            buttons.Margin = new Padding(0);
            buttons.Padding = new Padding(0, 4, 0, 0);

            _applyButton = UiTheme.CreateGradientButton("تطبيق وإعادة التشغيل", "refresh",
                UiTheme.CyanDeep, UiTheme.BlueDeep, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), Color.FromArgb(29, 78, 216));
            _applyButton.Size = new Size(196, 42);
            _applyButton.Margin = new Padding(0, 0, 10, 0);
            _applyButton.Click += delegate { Apply(); };

            _cancelButton = UiTheme.CreateDarkButton("إلغاء", "dismiss", Color.FromArgb(148, 163, 184));
            _cancelButton.Size = new Size(116, 42);
            _cancelButton.Margin = new Padding(0);
            _cancelButton.DialogResult = DialogResult.Cancel;

            buttons.Controls.Add(_applyButton);
            buttons.Controls.Add(_cancelButton);
            footer.Controls.Add(buttons, 0, 1);
            layout.Controls.Add(footer, 0, 8);

            AcceptButton = _applyButton;
            CancelButton = _cancelButton;

            MouseEventHandler beginDrag = delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) NativeMethods.BeginWindowDrag(Handle);
            };
            header.MouseDown += beginDrag;
            titleLabel.MouseDown += beginDrag;
            logo.MouseDown += beginDrag;

            Resize += delegate { UiChrome.ApplyRoundedRegion(this, 18); };
            Shown += delegate
            {
                UiChrome.ApplyRoundedRegion(this, 18);
                _portBox.FocusInput();
                _portBox.SelectAllInput();
            };
        }

        private static DarkTextBox CreateInput()
        {
            DarkTextBox box = new DarkTextBox();
            box.BackColor = UiTheme.Card;
            box.CornerRadius = 10;
            box.Font = new Font("Segoe UI", 10.5F);
            box.SetRtlInput(false);
            box.Dock = DockStyle.Fill;
            box.Margin = new Padding(0, 0, 0, 2);
            return box;
        }

        private static string[] BuildAddressOptions(string[] suggestedAddresses, string currentAddress)
        {
            System.Collections.Generic.List<string> list = new System.Collections.Generic.List<string>();
            list.Add("0.0.0.0");
            list.Add("127.0.0.1");
            if (suggestedAddresses != null)
            {
                for (int i = 0; i < suggestedAddresses.Length; i++)
                {
                    string value = (suggestedAddresses[i] ?? string.Empty).Trim();
                    if (value.Length > 0 && !list.Contains(value)) list.Add(value);
                }
            }
            string current = (currentAddress ?? string.Empty).Trim();
            if (current.Length > 0 && !list.Contains(current)) list.Add(current);
            return list.ToArray();
        }

        private void Apply()
        {
            _errorLabel.Text = string.Empty;
            string addressText = (_addressBox.Text ?? string.Empty).Trim();
            IPAddress address;
            if (!IPAddress.TryParse(addressText, out address))
            {
                _errorLabel.Text = "عنوان الاستماع يجب أن يكون عنوان IP صالحًا، مثل 0.0.0.0 أو 127.0.0.1.";
                _addressBox.FocusInput();
                return;
            }
            int port;
            if (!int.TryParse((_portBox.Text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out port) ||
                port < 1 || port > 65535)
            {
                _errorLabel.Text = "المنفذ يجب أن يكون رقمًا بين 1 و 65535.";
                _portBox.FocusInput();
                return;
            }

            string error = null;
            try
            {
                if (ApplyCallback != null) error = ApplyCallback(addressText, port);
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }

            if (!string.IsNullOrEmpty(error))
            {
                _errorLabel.Text = error;
                return;
            }

            SyncBuilderPort = _syncCheck.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }

        public static bool Show(IWin32Window owner, string currentAddress, int currentPort,
            string[] suggestedAddresses, Func<string, int, string> applyCallback, out bool syncBuilderPort)
        {
            syncBuilderPort = false;
            using (ListenSettingsDialog dialog = new ListenSettingsDialog(currentAddress, currentPort, suggestedAddresses, applyCallback))
            {
                DialogResult result = dialog.ShowDialog(owner);
                if (result == DialogResult.OK) syncBuilderPort = dialog.SyncBuilderPort;
                return result == DialogResult.OK;
            }
        }
    }
}
