using System;
using System.Drawing;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>Dark, rounded input dialog used for "new folder" and "rename".</summary>
    internal sealed class PromptDialog : Form
    {
        private readonly DarkTextBox _textBox;
        private readonly Label _errorLabel;
        private readonly DarkButton _okButton;
        private readonly DarkButton _cancelButton;

        public string Value { get; private set; }

        private PromptDialog(string title, string prompt, string initialValue)
        {
            Value = string.Empty;
            Text = title;
            Font = new Font("Segoe UI", 10F);
            BackColor = UiTheme.Card;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            TopMost = true;
            RightToLeft = RightToLeft.Yes;
            RightToLeftLayout = false;
            ClientSize = new Size(520, 272);

            DarkCardPanel root = UiTheme.CreateCard(UiTheme.Card, UiTheme.Card, UiTheme.Border, 18, 1);
            root.Dock = DockStyle.Fill;
            root.Padding = new Padding(24, 18, 24, 18);
            Controls.Add(root);

            TableLayoutPanel layout = new TableLayoutPanel();
            layout.Dock = DockStyle.Fill;
            layout.RightToLeft = RightToLeft.No;
            layout.ColumnCount = 1;
            layout.RowCount = 5;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 24F));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            layout.BackColor = UiTheme.Card;
            layout.Margin = new Padding(0);
            root.Controls.Add(layout);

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

            Label titleLabel = UiTheme.RtlLabel(title, 14F, FontStyle.Bold, UiTheme.Text, UiTheme.Card, false);
            titleLabel.Dock = DockStyle.Fill;
            titleLabel.Margin = new Padding(0);

            PictureBox logo = new PictureBox();
            logo.Image = IconFactory.LogoImage;
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.BackColor = UiTheme.Card;
            logo.Dock = DockStyle.Fill;
            logo.Margin = new Padding(8, 2, 0, 2);
            logo.TabStop = false;

            header.Controls.Add(titleLabel, 0, 0);
            header.Controls.Add(logo, 1, 0);

            Label fieldCaption = UiTheme.RtlLabel(prompt, 9.25F, FontStyle.Regular,
                Color.FromArgb(165, 180, 205), UiTheme.Card, false);
            fieldCaption.Dock = DockStyle.Fill;
            fieldCaption.Margin = new Padding(2, 0, 2, 2);

            _textBox = new DarkTextBox();
            _textBox.BackColor = UiTheme.Card;
            _textBox.CornerRadius = 11;
            _textBox.Font = new Font("Segoe UI", 11F);
            _textBox.SetRtlInput(true);
            _textBox.Dock = DockStyle.Fill;
            _textBox.Margin = new Padding(0, 0, 0, 2);
            _textBox.MaxLength = 255;
            _textBox.Text = initialValue ?? string.Empty;

            _errorLabel = UiTheme.RtlLabel(string.Empty, 9F, FontStyle.Regular, UiTheme.Red, UiTheme.Card, false);
            _errorLabel.Dock = DockStyle.Fill;
            _errorLabel.Margin = new Padding(2, 2, 0, 0);

            FlowLayoutPanel buttons = new FlowLayoutPanel();
            buttons.Dock = DockStyle.Fill;
            buttons.RightToLeft = RightToLeft.No;
            buttons.FlowDirection = FlowDirection.LeftToRight;
            buttons.WrapContents = false;
            buttons.BackColor = UiTheme.Card;
            buttons.Margin = new Padding(0);
            buttons.Padding = new Padding(0, 8, 0, 0);

            _okButton = UiTheme.CreateGradientButton("موافق", "check",
                UiTheme.CyanDeep, UiTheme.Blue, Color.FromArgb(34, 211, 238), Color.FromArgb(96, 165, 250),
                Color.FromArgb(8, 145, 178), UiTheme.BlueDeep);
            _okButton.Size = new Size(134, 42);
            _okButton.Margin = new Padding(0, 0, 10, 0);
            _okButton.Click += delegate { TryAccept(); };

            _cancelButton = UiTheme.CreateDarkButton("إلغاء", "dismiss", Color.FromArgb(148, 163, 184));
            _cancelButton.Size = new Size(116, 42);
            _cancelButton.Margin = new Padding(0);
            _cancelButton.DialogResult = DialogResult.Cancel;

            buttons.Controls.Add(_okButton);
            buttons.Controls.Add(_cancelButton);

            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(fieldCaption, 0, 1);
            layout.Controls.Add(_textBox, 0, 2);
            layout.Controls.Add(_errorLabel, 0, 3);
            layout.Controls.Add(buttons, 0, 4);

            AcceptButton = _okButton;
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
                _textBox.FocusInput();
                _textBox.SelectAllInput();
            };
        }

        private void TryAccept()
        {
            string value = _textBox.Text.Trim();
            if (value.Length == 0)
            {
                _errorLabel.Text = "الرجاء إدخال اسم.";
                _textBox.FocusInput();
                return;
            }
            _errorLabel.Text = string.Empty;
            Value = value;
            DialogResult = DialogResult.OK;
            Close();
        }

        public static string Show(IWin32Window owner, string title, string prompt, string initialValue)
        {
            using (PromptDialog dialog = new PromptDialog(title, prompt, initialValue))
            {
                return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.Value : null;
            }
        }
    }
}
