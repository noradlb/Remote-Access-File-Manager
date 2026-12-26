using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>Read-only rounded path display with a folder icon, themed for the dark UI.</summary>
    internal sealed class DarkPathBar : Panel
    {
        private readonly TextBox _textBox = new TextBox();
        private readonly PictureBox _icon = new PictureBox();

        public string PathText
        {
            get { return _textBox.Text; }
            set { _textBox.Text = value ?? string.Empty; }
        }

        public DarkPathBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = UiTheme.Card;
            Padding = new Padding(0);

            _icon.Image = IconFactory.GetToolIcon("folder");
            _icon.SizeMode = PictureBoxSizeMode.CenterImage;
            _icon.BackColor = UiTheme.Field;
            _icon.TabStop = false;

            _textBox.BorderStyle = BorderStyle.None;
            _textBox.ReadOnly = true;
            _textBox.BackColor = UiTheme.Field;
            _textBox.ForeColor = UiTheme.TextSoft;
            _textBox.RightToLeft = RightToLeft.No;
            _textBox.TabStop = false;
            _textBox.Font = new Font("Segoe UI", 10F);
            _textBox.Text = "\\";

            Controls.Add(_icon);
            Controls.Add(_textBox);
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            LayoutChildren();
        }

        protected override void OnResize(EventArgs eventargs)
        {
            base.OnResize(eventargs);
            LayoutChildren();
        }

        private void LayoutChildren()
        {
            int pad = 10;
            int iconSize = 24;
            int iconX = Width - pad - iconSize + 2;
            _icon.Bounds = new Rectangle(iconX, (Height - iconSize) / 2, iconSize, iconSize);

            int textX = 12;
            int textWidth = Math.Max(20, iconX - 6 - textX);
            int textHeight = _textBox.PreferredHeight;
            _textBox.Bounds = new Rectangle(textX, (Height - textHeight) / 2, textWidth, textHeight);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = IconFactory.RoundedRect(rect, 10f))
            {
                using (SolidBrush fill = new SolidBrush(UiTheme.Field)) g.FillPath(fill, path);
                using (Pen pen = new Pen(Color.FromArgb(40, 60, 98), 1f)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>Owner-drawn connected-devices list with dark cards, icons and online dots.</summary>
    internal sealed class AgentListBox : ListBox
    {
        private readonly Font _titleFont = new Font("Segoe UI", 9.75F, FontStyle.Bold);
        private readonly Font _subFont = new Font("Segoe UI", 9F, FontStyle.Regular);
        private int _hoverIndex = -1;

        public AgentListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 70;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            BackColor = UiTheme.Card;
            RightToLeft = RightToLeft.No;
            HorizontalScrollbar = false;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            SetStyle(ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Items.Count == 0)
            {
                Rectangle area = new Rectangle(12, 0, Math.Max(10, ClientSize.Width - 24), ClientSize.Height);
                TextRenderer.DrawText(e.Graphics, "لا توجد أجهزة متصلة بعد.\nشغّل الوكيل وسيظهر هنا تلقائيًا.",
                    _subFont, area, Color.FromArgb(100, 116, 139),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.WordBreak | TextFormatFlags.RightToLeft);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = IndexFromPoint(e.Location);
            if (index != _hoverIndex)
            {
                int previous = _hoverIndex;
                _hoverIndex = index;
                InvalidateRow(previous);
                InvalidateRow(_hoverIndex);
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hoverIndex != -1)
            {
                int previous = _hoverIndex;
                _hoverIndex = -1;
                InvalidateRow(previous);
            }
        }

        private void InvalidateRow(int index)
        {
            if (index >= 0 && index < Items.Count)
            {
                Invalidate(GetItemRectangle(index));
            }
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            ClientSession session = Items[e.Index] as ClientSession;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            Rectangle bounds = e.Bounds;
            using (SolidBrush back = new SolidBrush(UiTheme.Card))
            {
                g.FillRectangle(back, bounds);
            }

            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            RectangleF cardRect = new RectangleF(bounds.X + 2, bounds.Y + 4, bounds.Width - 5, bounds.Height - 8);
            Color cardFill = selected ? Color.FromArgb(21, 43, 85) : (e.Index == _hoverIndex ? Color.FromArgb(18, 34, 64) : Color.FromArgb(15, 28, 55));
            Color cardBorder = selected ? Color.FromArgb(59, 130, 246) : Color.FromArgb(30, 48, 84);

            using (GraphicsPath path = IconFactory.RoundedRect(cardRect, 12f))
            {
                using (SolidBrush fill = new SolidBrush(cardFill)) g.FillPath(fill, path);
                using (Pen pen = new Pen(cardBorder, selected ? 1.4f : 1f)) g.DrawPath(pen, path);
            }

            if (selected)
            {
                using (SolidBrush accent = new SolidBrush(UiTheme.Cyan))
                {
                    RectangleF bar = new RectangleF(cardRect.X + 1, cardRect.Y + 12, 3, cardRect.Height - 24);
                    using (GraphicsPath barPath = IconFactory.RoundedRect(bar, 1.5f))
                    {
                        g.FillPath(accent, barPath);
                    }
                }
            }

            Bitmap tile = IconFactory.GetAgentTile();
            int iconX = bounds.X + 14;
            int iconY = bounds.Y + (bounds.Height - tile.Height) / 2;
            g.DrawImage(tile, iconX, iconY, tile.Width, tile.Height);

            bool online = session != null && !session.IsClosed;
            using (SolidBrush ring = new SolidBrush(cardFill))
            {
                g.FillEllipse(ring, iconX + tile.Width - 16, iconY + tile.Height - 16, 15, 15);
            }
            using (SolidBrush dot = new SolidBrush(online ? Color.FromArgb(34, 197, 94) : Color.FromArgb(148, 163, 184)))
            {
                g.FillEllipse(dot, iconX + tile.Width - 13, iconY + tile.Height - 13, 9, 9);
            }

            int textX = iconX + tile.Width + 12;
            int textWidth = Math.Max(10, bounds.Right - textX - 12);
            string title = session != null ? session.DisplayName : string.Empty;
            string subtitle = session != null ? session.EndPoint : string.Empty;
            int titleY = bounds.Y + 14;
            int subY = bounds.Y + 36;

            TextFormatFlags titleFlags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (ContainsArabic(title)) titleFlags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
            TextRenderer.DrawText(g, title, _titleFont, new Rectangle(textX, titleY, textWidth, 22),
                Color.FromArgb(241, 245, 249), titleFlags);
            TextRenderer.DrawText(g, subtitle, _subFont, new Rectangle(textX, subY, textWidth, 20),
                Color.FromArgb(143, 164, 198),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        private static bool ContainsArabic(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (text[i] >= '\u0600' && text[i] <= '\u06FF') return true;
            }
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _titleFont.Dispose();
                _subFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
