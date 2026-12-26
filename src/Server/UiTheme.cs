using System.Drawing;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal static class UiTheme
    {
        public static readonly Color Background = Color.FromArgb(7, 12, 24);
        public static readonly Color Header = Color.FromArgb(10, 17, 34);
        public static readonly Color Footer = Color.FromArgb(9, 15, 30);
        public static readonly Color Card = Color.FromArgb(13, 23, 45);
        public static readonly Color CardAlt = Color.FromArgb(17, 29, 55);
        public static readonly Color Field = Color.FromArgb(8, 15, 31);
        public static readonly Color Border = Color.FromArgb(33, 48, 79);
        public static readonly Color BorderSoft = Color.FromArgb(24, 36, 62);
        public static readonly Color Text = Color.FromArgb(241, 245, 249);
        public static readonly Color TextSoft = Color.FromArgb(203, 213, 225);
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);
        public static readonly Color Dim = Color.FromArgb(100, 116, 139);

        public static readonly Color Cyan = Color.FromArgb(34, 211, 238);
        public static readonly Color CyanDeep = Color.FromArgb(6, 182, 212);
        public static readonly Color Blue = Color.FromArgb(59, 130, 246);
        public static readonly Color BlueDeep = Color.FromArgb(37, 99, 235);
        public static readonly Color Indigo = Color.FromArgb(99, 102, 241);
        public static readonly Color IndigoDeep = Color.FromArgb(79, 70, 229);
        public static readonly Color Emerald = Color.FromArgb(52, 211, 153);
        public static readonly Color Success = Color.FromArgb(52, 211, 153);
        public static readonly Color EmeraldDeep = Color.FromArgb(16, 185, 129);
        public static readonly Color TealDeep = Color.FromArgb(5, 150, 105);
        public static readonly Color Amber = Color.FromArgb(251, 191, 36);
        public static readonly Color AmberDeep = Color.FromArgb(245, 158, 11);
        public static readonly Color Red = Color.FromArgb(248, 113, 113);
        public static readonly Color RedDeep = Color.FromArgb(239, 68, 68);
        public static readonly Color RoseDeep = Color.FromArgb(225, 29, 72);
        public static readonly Color Violet = Color.FromArgb(196, 181, 253);
        public static readonly Color VioletDeep = Color.FromArgb(139, 92, 246);

        /// <summary>
        /// Creates a label. When rtl is true, ContentAlignment.MiddleLeft is the visual
        /// start side (the right side), because WinForms mirrors alignment for RTL controls.
        /// </summary>
        public static Label CreateLabel(string text, float size, FontStyle style, Color foreColor,
            Color backColor, ContentAlignment align, bool rtl, bool autoSize)
        {
            Label label = new Label();
            label.Text = text ?? string.Empty;
            label.Font = new Font("Segoe UI", size, style);
            label.ForeColor = foreColor;
            label.BackColor = backColor;
            label.RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
            label.TextAlign = align;
            label.AutoSize = autoSize;
            label.UseMnemonic = false;
            label.Margin = new Padding(0);
            return label;
        }

        /// <summary>A right-to-left label whose text starts at the visual right side.</summary>
        public static Label RtlLabel(string text, float size, FontStyle style, Color foreColor,
            Color backColor, bool autoSize)
        {
            return CreateLabel(text, size, style, foreColor, backColor, ContentAlignment.MiddleLeft, true, autoSize);
        }

        public static Label CenteredLabel(string text, float size, FontStyle style, Color foreColor,
            Color backColor, bool autoSize)
        {
            return CreateLabel(text, size, style, foreColor, backColor, ContentAlignment.MiddleCenter, true, autoSize);
        }

        /// <summary>Creates a gradient-filled dark button with optional themed icon.</summary>
        public static DarkButton CreateGradientButton(string text, string iconKey,
            Color fill1, Color fill2, Color hover1, Color hover2, Color pressed1, Color pressed2)
        {
            DarkButton button = new DarkButton();
            button.Text = text;
            button.Font = new Font("Segoe UI", 9.75F, FontStyle.Bold);
            button.CornerRadius = 12;
            button.ForeColor = Color.White;
            button.NormalBack = fill1;
            button.NormalBack2 = fill2;
            button.HoverBack = hover1;
            button.HoverBack2 = hover2;
            button.PressedBack = pressed1;
            button.PressedBack2 = pressed2;
            button.BorderThickness = 0;
            button.BorderColor = Color.Transparent;
            button.DisabledBack = Color.FromArgb(21, 33, 59);
            button.DisabledBack2 = Color.FromArgb(21, 33, 59);
            button.DisabledBorder = Color.FromArgb(30, 45, 74);
            button.DisabledForeColor = Color.FromArgb(92, 107, 133);
            button.RightToLeft = RightToLeft.Yes;
            button.Cursor = Cursors.Hand;
            if (!string.IsNullOrEmpty(iconKey))
            {
                button.Image = IconFactory.GetMonochromeToolIcon(iconKey, Color.White);
                button.IconSize = 20;
                button.IconSpacing = 8;
            }
            return button;
        }

        public static DarkButton CreateTintedButton(string text, string iconKey,
            Color fill, Color hover, Color pressed, Color border, Color foreColor, Color iconColor)
        {
            DarkButton button = new DarkButton();
            button.Text = text;
            button.Font = new Font("Segoe UI", 9.75F, FontStyle.Bold);
            button.CornerRadius = 11;
            button.NormalBack = fill;
            button.NormalBack2 = fill;
            button.HoverBack = hover;
            button.HoverBack2 = hover;
            button.PressedBack = pressed;
            button.PressedBack2 = pressed;
            button.BorderColor = border;
            button.BorderThickness = 1;
            button.ForeColor = foreColor;
            button.DisabledBack = Color.FromArgb(14, 23, 42);
            button.DisabledBack2 = Color.FromArgb(14, 23, 42);
            button.DisabledBorder = Color.FromArgb(24, 36, 60);
            button.DisabledForeColor = Color.FromArgb(88, 102, 128);
            button.RightToLeft = RightToLeft.Yes;
            button.Cursor = Cursors.Hand;
            if (!string.IsNullOrEmpty(iconKey))
            {
                button.Image = IconFactory.GetMonochromeToolIcon(iconKey, iconColor);
                button.IconSize = 20;
                button.IconSpacing = 8;
            }
            return button;
        }

        public static DarkButton CreateDarkButton(string text, string iconKey, Color iconColor)
        {
            return CreateTintedButton(text, iconKey,
                Color.FromArgb(17, 29, 54), Color.FromArgb(27, 44, 79), Color.FromArgb(36, 56, 95),
                Color.FromArgb(43, 63, 102), TextSoft, iconColor);
        }

        public static DarkCardPanel CreateCard(Color fill, Color fill2, Color border, int radius, int borderThickness)
        {
            DarkCardPanel card = new DarkCardPanel();
            card.FillColor = fill;
            card.FillColor2 = fill2;
            card.BorderColor = border;
            card.BorderThickness = borderThickness;
            card.CornerRadius = radius;
            card.RightToLeft = RightToLeft.No;
            card.Margin = new Padding(0);
            return card;
        }
    }
}
