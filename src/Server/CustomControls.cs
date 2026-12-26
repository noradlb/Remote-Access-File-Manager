using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>Native WinForms button painted in the dark theme, with optional gradient fill.</summary>
    internal sealed class DarkButton : Button
    {
        private bool _hover;
        private bool _pressed;

        public Color NormalBack = Color.FromArgb(17, 29, 54);
        public Color NormalBack2 = Color.FromArgb(17, 29, 54);
        public Color HoverBack = Color.FromArgb(27, 44, 79);
        public Color HoverBack2 = Color.FromArgb(27, 44, 79);
        public Color PressedBack = Color.FromArgb(36, 56, 95);
        public Color PressedBack2 = Color.FromArgb(36, 56, 95);
        public Color BorderColor = Color.FromArgb(43, 63, 102);
        public int BorderThickness = 1;
        public int CornerRadius = 11;
        public Color DisabledBack = Color.FromArgb(21, 33, 59);
        public Color DisabledBack2 = Color.FromArgb(21, 33, 59);
        public Color DisabledBorder = Color.FromArgb(30, 45, 74);
        public Color DisabledForeColor = Color.FromArgb(92, 107, 133);
        public int IconSize = 20;
        public int IconSpacing = 8;

        public DarkButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = false;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.75F, FontStyle.Bold);
            ForeColor = UiTheme.TextSoft;
            Height = 36;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs mevent)
        {
            if (mevent.Button == MouseButtons.Left)
            {
                _pressed = true;
                Invalidate();
            }
            base.OnMouseDown(mevent);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            _pressed = false;
            Invalidate();
            base.OnMouseUp(mevent);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            _hover = false;
            _pressed = false;
            Invalidate();
            base.OnEnabledChanged(e);
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs pevent)
        {
            Graphics g = pevent.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            Color c1;
            Color c2;
            Color border;
            Color textColor;
            if (!Enabled)
            {
                c1 = DisabledBack;
                c2 = DisabledBack2;
                border = DisabledBorder;
                textColor = DisabledForeColor;
            }
            else if (_pressed)
            {
                c1 = PressedBack;
                c2 = PressedBack2;
                border = BorderColor;
                textColor = ForeColor;
            }
            else if (_hover)
            {
                c1 = HoverBack;
                c2 = HoverBack2;
                border = BorderColor;
                textColor = ForeColor;
            }
            else
            {
                c1 = NormalBack;
                c2 = NormalBack2;
                border = BorderColor;
                textColor = ForeColor;
            }

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = IconFactory.RoundedRect(rect, CornerRadius))
            {
                if (c1 != c2)
                {
                    using (LinearGradientBrush brush = new LinearGradientBrush(rect, c1, c2, 0F))
                    {
                        brush.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(brush, path);
                    }
                }
                else
                {
                    using (SolidBrush brush = new SolidBrush(c1)) g.FillPath(brush, path);
                }

                if (BorderThickness > 0)
                {
                    using (Pen pen = new Pen(border, BorderThickness)) g.DrawPath(pen, path);
                }

                if (Focused && ShowFocusCues && Enabled)
                {
                    RectangleF innerRect = RectangleF.Inflate(rect, -2f, -2f);
                    using (GraphicsPath inner = IconFactory.RoundedRect(innerRect, Math.Max(2f, CornerRadius - 2f)))
                    using (Pen focusPen = new Pen(Color.FromArgb(130, 96, 165, 250), 1f))
                    {
                        g.DrawPath(focusPen, inner);
                    }
                }
            }

            bool rtl = RightToLeft == RightToLeft.Yes;
            int pad = 11;
            Image icon = Image;
            Rectangle iconRect = Rectangle.Empty;
            Rectangle textRect;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;

            if (rtl)
            {
                if (icon != null)
                {
                    iconRect = new Rectangle(Width - pad - IconSize, (Height - IconSize) / 2, IconSize, IconSize);
                    textRect = new Rectangle(pad, 0, Math.Max(0, iconRect.Left - IconSpacing - pad), Height);
                }
                else
                {
                    textRect = new Rectangle(pad, 0, Math.Max(0, Width - 2 * pad), Height);
                }
                flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
            }
            else
            {
                if (icon != null)
                {
                    iconRect = new Rectangle(pad, (Height - IconSize) / 2, IconSize, IconSize);
                    textRect = new Rectangle(iconRect.Right + IconSpacing, 0, Math.Max(0, Width - iconRect.Right - IconSpacing - pad), Height);
                }
                else
                {
                    textRect = new Rectangle(pad, 0, Math.Max(0, Width - 2 * pad), Height);
                }
                flags |= TextFormatFlags.Left;
            }

            if (icon != null)
            {
                if (Enabled)
                {
                    g.DrawImage(icon, iconRect);
                }
                else
                {
                    using (ImageAttributes attributes = new ImageAttributes())
                    {
                        ColorMatrix matrix = new ColorMatrix();
                        matrix.Matrix33 = 0.36f;
                        attributes.SetColorMatrix(matrix);
                        attributes.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(icon, iconRect, 0, 0, icon.Width, icon.Height, GraphicsUnit.Pixel, attributes);
                    }
                }
            }

            TextRenderer.DrawText(g, Text, Font, textRect, textColor, flags);
        }
    }

    /// <summary>Rounded dark card with an optional vertical gradient and border.</summary>
    internal sealed class DarkCardPanel : Panel
    {
        private Color _fillColor = UiTheme.Card;
        private Color _fillColor2 = Color.Empty;
        public Color BorderColor = UiTheme.Border;
        public int BorderThickness = 1;
        public int CornerRadius = 18;

        public Color FillColor
        {
            get { return _fillColor; }
            set { _fillColor = value; BackColor = value; Invalidate(); }
        }

        public Color FillColor2
        {
            get { return _fillColor2; }
            set { _fillColor2 = value; Invalidate(); }
        }

        // Compatibility aliases kept so layout code can stay declarative.
        public Color FillGradientColor
        {
            get { return _fillColor2; }
            set { _fillColor2 = value; Invalidate(); }
        }

        public int BorderRadius
        {
            get { return CornerRadius; }
            set { CornerRadius = value; Invalidate(); }
        }

        public bool ShowShadow { get; set; }
        public int ShadowSize { get; set; }
        public int ShadowOffsetY { get; set; }
        public Color ShadowColor { get; set; }

        public DarkCardPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = _fillColor;
            RightToLeft = RightToLeft.No;
            Margin = new Padding(0);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Color parentBack = Parent != null ? Parent.BackColor : UiTheme.Background;
            g.Clear(parentBack);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Width <= 2 || Height <= 2) return;
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = IconFactory.RoundedRect(rect, CornerRadius))
            {
                if (_fillColor2 != Color.Empty && _fillColor2 != _fillColor)
                {
                    using (LinearGradientBrush brush = new LinearGradientBrush(
                        new RectangleF(0, 0, Width, Height), _fillColor, _fillColor2, 90F))
                    {
                        brush.WrapMode = WrapMode.TileFlipXY;
                        g.FillPath(brush, path);
                    }
                }
                else
                {
                    using (SolidBrush brush = new SolidBrush(_fillColor)) g.FillPath(brush, path);
                }
                if (BorderThickness > 0)
                {
                    using (Pen pen = new Pen(BorderColor, BorderThickness)) g.DrawPath(pen, path);
                }
            }
        }
    }

    /// <summary>Thin horizontal gradient strip used under the header.</summary>
    internal sealed class GradientStrip : Control
    {
        public Color StartColor = UiTheme.CyanDeep;
        public Color EndColor = UiTheme.Indigo;
        public float Angle = 0F;

        public GradientStrip()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            using (LinearGradientBrush brush = new LinearGradientBrush(ClientRectangle, StartColor, EndColor, Angle))
            {
                brush.WrapMode = WrapMode.TileFlipXY;
                e.Graphics.FillRectangle(brush, ClientRectangle);
            }
        }
    }

    internal enum DarkInputMode
    {
        Any,
        Digits
    }

    /// <summary>Rounded dark input field that wraps a borderless native TextBox.</summary>
    internal sealed class DarkTextBox : Control
    {
        private readonly TextBox _inner = new TextBox();
        private DarkInputMode _inputMode = DarkInputMode.Any;
        private bool _filtering;

        public new event EventHandler TextChanged;

        public Color FillColor = UiTheme.Field;
        public Color BorderColor = Color.FromArgb(38, 58, 94);
        public Color FocusBorderColor = Color.FromArgb(56, 189, 248);
        public int CornerRadius = 10;

        public new string Text
        {
            get { return _inner.Text; }
            set { _inner.Text = value ?? string.Empty; }
        }

        public bool ReadOnly
        {
            get { return _inner.ReadOnly; }
            set
            {
                _inner.ReadOnly = value;
                _inner.TabStop = !value;
                Invalidate();
            }
        }

        public int MaxLength
        {
            get { return _inner.MaxLength; }
            set { _inner.MaxLength = value; }
        }

        public int SelectionStart
        {
            get { return _inner.SelectionStart; }
            set { _inner.SelectionStart = value; }
        }

        public DarkInputMode InputMode
        {
            get { return _inputMode; }
            set { _inputMode = value; }
        }

        public Color InputForeColor
        {
            get { return _inner.ForeColor; }
            set { _inner.ForeColor = value; }
        }

        public DarkTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = UiTheme.Card;
            TabStop = false;

            _inner.BorderStyle = BorderStyle.None;
            _inner.BackColor = FillColor;
            _inner.ForeColor = UiTheme.Text;
            _inner.Font = new Font("Segoe UI", 10.5F);
            _inner.TabStop = true;
            _inner.TextChanged += InnerTextChanged;
            _inner.KeyPress += InnerKeyPress;
            _inner.Enter += delegate { Invalidate(); };
            _inner.Leave += delegate { Invalidate(); };
            Controls.Add(_inner);
            Font = _inner.Font;
            LayoutInner();
        }

        public void SetRtlInput(bool rtl)
        {
            _inner.RightToLeft = rtl ? RightToLeft.Yes : RightToLeft.No;
            _inner.TextAlign = rtl ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        }

        public void SetTextAlignment(HorizontalAlignment alignment)
        {
            _inner.TextAlign = alignment;
        }

        public void FocusInput()
        {
            _inner.Focus();
        }

        public void SelectAllInput()
        {
            _inner.SelectAll();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            if (_inner != null)
            {
                _inner.Font = Font;
                LayoutInner();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutInner();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            LayoutInner();
        }

        private void LayoutInner()
        {
            if (_inner == null) return;
            int padX = 12;
            int textHeight = _inner.PreferredHeight;
            int y = Math.Max(1, (Height - textHeight) / 2);
            _inner.SetBounds(padX, y, Math.Max(10, Width - 2 * padX), textHeight);
        }

        private void InnerKeyPress(object sender, KeyPressEventArgs e)
        {
            if (_inputMode == DarkInputMode.Digits && !char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar))
            {
                e.Handled = true;
            }
        }

        private void InnerTextChanged(object sender, EventArgs e)
        {
            if (_inputMode == DarkInputMode.Digits && !_filtering)
            {
                string current = _inner.Text ?? string.Empty;
                System.Text.StringBuilder digits = new System.Text.StringBuilder(current.Length);
                for (int i = 0; i < current.Length; i++)
                {
                    if (char.IsDigit(current[i])) digits.Append(current[i]);
                }
                string filtered = digits.ToString();
                if (filtered != current)
                {
                    _filtering = true;
                    int caret = Math.Min(_inner.SelectionStart, filtered.Length);
                    _inner.Text = filtered;
                    _inner.SelectionStart = caret;
                    _filtering = false;
                }
            }
            EventHandler handler = TextChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (_inner != null) _inner.Enabled = Enabled;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _inner.Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Width <= 2 || Height <= 2) return;
            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color activeBorder = (Enabled && (_inner.Focused || ContainsFocus)) ? FocusBorderColor : BorderColor;
            using (GraphicsPath path = IconFactory.RoundedRect(rect, CornerRadius))
            {
                using (SolidBrush fill = new SolidBrush(Enabled ? FillColor : Color.FromArgb(10, 18, 34))) g.FillPath(fill, path);
                using (Pen pen = new Pen(activeBorder, (_inner.Focused || ContainsFocus) ? 1.4f : 1f)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>Owner-drawn dark checkbox with RTL text and a Fluent check mark.</summary>
    internal sealed class DarkCheckBox : Control
    {
        private bool _checked;
        private bool _hover;
        public event EventHandler CheckedChanged;

        public Color CheckedColor = UiTheme.BlueDeep;
        public Color BoxBackColor = UiTheme.Field;
        public Color BorderColor = Color.FromArgb(71, 85, 105);
        public Color HoverBorderColor = Color.FromArgb(100, 116, 139);
        public Color DisabledTextColor = Color.FromArgb(100, 116, 139);
        public Color CheckMarkColor { get; set; }

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                Invalidate();
                EventHandler handler = CheckedChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        public DarkCheckBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            ForeColor = UiTheme.TextSoft;
            BackColor = UiTheme.Card;
            RightToLeft = RightToLeft.Yes;
            Height = 34;
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hover = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hover = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseUp(MouseEventArgs mevent)
        {
            base.OnMouseUp(mevent);
            if (mevent.Button == MouseButtons.Left && Enabled && ClientRectangle.Contains(mevent.Location))
            {
                Focus();
                Checked = !Checked;
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space && Enabled)
            {
                Checked = !Checked;
                e.Handled = true;
            }
        }

        protected override void OnGotFocus(EventArgs e)
        {
            Invalidate();
            base.OnGotFocus(e);
        }

        protected override void OnLostFocus(EventArgs e)
        {
            Invalidate();
            base.OnLostFocus(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            bool rtl = RightToLeft == RightToLeft.Yes;
            int boxSize = 18;
            int boxX = rtl ? Width - 6 - boxSize : 6;
            int boxY = (Height - boxSize) / 2;
            RectangleF boxRect = new RectangleF(boxX + 0.5f, boxY + 0.5f, boxSize - 1f, boxSize - 1f);
            using (GraphicsPath path = IconFactory.RoundedRect(boxRect, 5f))
            {
                using (SolidBrush fill = new SolidBrush(_checked && Enabled ? CheckedColor : BoxBackColor)) g.FillPath(fill, path);
                Color border = _checked && Enabled ? CheckedColor : (_hover && Enabled ? HoverBorderColor : BorderColor);
                using (Pen pen = new Pen(border, 1.2f)) g.DrawPath(pen, path);
            }
            if (_checked)
            {
                Bitmap check = IconFactory.GetMonochromeToolIcon("check", Color.White);
                g.DrawImage(check, new Rectangle(boxX + 2, boxY + 2, boxSize - 4, boxSize - 4));
            }
            if (Focused && ShowFocusCues)
            {
                using (Pen focus = new Pen(Color.FromArgb(120, 96, 165, 250), 1f))
                {
                    g.DrawRectangle(focus, 1, 1, Width - 3, Height - 3);
                }
            }

            int gap = 8;
            int textPad = 4;
            Rectangle textRect;
            TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (rtl)
            {
                textRect = new Rectangle(textPad, 0, Math.Max(0, boxX - gap - textPad), Height);
                flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
            }
            else
            {
                int left = boxX + boxSize + gap;
                textRect = new Rectangle(left, 0, Math.Max(0, Width - left - textPad), Height);
                flags |= TextFormatFlags.Left;
            }
            TextRenderer.DrawText(g, Text, Font, textRect, Enabled ? ForeColor : DisabledTextColor, flags);
        }
    }

    /// <summary>Slim custom progress bar with optional indeterminate animation.</summary>
    internal sealed class SlimProgressBar : Control
    {
        private readonly Timer _timer = new Timer();
        private float _value;
        private bool _indeterminate;
        private int _tick;

        public Color BarColor = UiTheme.Cyan;
        public Color BarGradientColor = UiTheme.Indigo;
        public Color TrackColor = Color.FromArgb(22, 35, 63);
        public int CornerRadius = 6;

        public float Value
        {
            get { return _value; }
            set
            {
                _value = Math.Max(0f, Math.Min(100f, value));
                Invalidate();
            }
        }

        public bool Indeterminate
        {
            get { return _indeterminate; }
            set
            {
                _indeterminate = value;
                UpdateTimer();
                Invalidate();
            }
        }

        public SlimProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            TabStop = false;
            _timer.Interval = 30;
            _timer.Tick += delegate
            {
                _tick = (_tick + 2) % 100;
                Invalidate();
            };
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateTimer();
        }

        private void UpdateTimer()
        {
            _timer.Enabled = _indeterminate && Visible;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Footer);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Width <= 4 || Height <= 2) return;

            int barHeight = Math.Min(10, Math.Max(6, Height - 2));
            int y = (Height - barHeight) / 2;
            RectangleF track = new RectangleF(0, y, Width, barHeight);
            using (GraphicsPath trackPath = IconFactory.RoundedRect(track, CornerRadius))
            {
                using (SolidBrush brush = new SolidBrush(TrackColor)) g.FillPath(brush, trackPath);
                GraphicsState state = g.Save();
                g.SetClip(trackPath);
                if (_indeterminate)
                {
                    float segment = Math.Max(36f, Width * 0.30f);
                    float travel = Width + segment;
                    float x = -segment + (_tick / 100f) * travel;
                    RectangleF bar = new RectangleF(x, y, segment, barHeight);
                    using (LinearGradientBrush gradient = new LinearGradientBrush(
                        new RectangleF(x - 1, y, segment + 2, barHeight), BarColor, BarGradientColor, 0F))
                    {
                        gradient.WrapMode = WrapMode.TileFlipXY;
                        g.FillRectangle(gradient, bar);
                    }
                }
                else if (_value > 0f)
                {
                    float width = Width * (_value / 100f);
                    if (width < 2f) width = 2f;
                    using (LinearGradientBrush gradient = new LinearGradientBrush(
                        new RectangleF(0, y, Math.Max(width, 2f), barHeight), BarColor, BarGradientColor, 0F))
                    {
                        gradient.WrapMode = WrapMode.TileFlipXY;
                        g.FillRectangle(gradient, new RectangleF(0, y, width, barHeight));
                    }
                }
                g.Restore(state);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Three colored window buttons (minimize, maximize, close) for the borderless window.</summary>
    internal sealed class WindowControlBox : Control
    {
        private int _hover = -1;
        private bool _maximized;

        public event EventHandler MinimizeClicked;
        public event EventHandler MaximizeClicked;
        public event EventHandler CloseClicked;

        public bool Maximized
        {
            get { return _maximized; }
            set { _maximized = value; Invalidate(); }
        }

        public WindowControlBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.SupportsTransparentBackColor, true);
            BackColor = UiTheme.Header;
            Size = new Size(76, 34);
            TabStop = false;
            Cursor = Cursors.Hand;
        }

        private static int CenterX(int index)
        {
            return 14 + index * 22;
        }

        private int HitTest(int x, int y)
        {
            int cy = Height / 2;
            if (Math.Abs(y - cy) > 12) return -1;
            for (int i = 0; i < 3; i++)
            {
                if (Math.Abs(x - CenterX(i)) <= 11) return i;
            }
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int index = HitTest(e.X, e.Y);
            if (index != _hover)
            {
                _hover = index;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1)
            {
                _hover = -1;
                Invalidate();
            }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            int index = HitTest(e.X, e.Y);
            if (index == 0 && MinimizeClicked != null) MinimizeClicked(this, EventArgs.Empty);
            else if (index == 1 && MaximizeClicked != null) MaximizeClicked(this, EventArgs.Empty);
            else if (index == 2 && CloseClicked != null) CloseClicked(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color[] colors = new Color[]
            {
                Color.FromArgb(251, 191, 36),
                Color.FromArgb(52, 211, 153),
                Color.FromArgb(248, 113, 113)
            };
            int cy = Height / 2;
            for (int i = 0; i < 3; i++)
            {
                int cx = CenterX(i);
                if (_hover == i)
                {
                    using (SolidBrush halo = new SolidBrush(Color.FromArgb(40, 148, 163, 184)))
                    {
                        g.FillEllipse(halo, cx - 12, cy - 12, 24, 24);
                    }
                }
                using (SolidBrush brush = new SolidBrush(colors[i]))
                {
                    g.FillEllipse(brush, cx - 6, cy - 6, 12, 12);
                }
                if (_hover == i)
                {
                    using (Pen glyph = new Pen(Color.FromArgb(180, 15, 23, 42), 1.7f))
                    {
                        glyph.StartCap = LineCap.Round;
                        glyph.EndCap = LineCap.Round;
                        if (i == 0)
                        {
                            g.DrawLine(glyph, cx - 3, cy, cx + 3, cy);
                        }
                        else if (i == 1)
                        {
                            if (_maximized)
                            {
                                g.DrawRectangle(glyph, cx - 3, cy - 1, 5, 5);
                                g.DrawLine(glyph, cx - 1, cy - 1, cx - 1, cy - 3);
                                g.DrawLine(glyph, cx - 1, cy - 3, cx + 3, cy - 3);
                                g.DrawLine(glyph, cx + 3, cy - 3, cx + 3, cy + 1);
                            }
                            else
                            {
                                g.DrawRectangle(glyph, cx - 3, cy - 3, 6, 6);
                            }
                        }
                        else
                        {
                            g.DrawLine(glyph, cx - 3, cy - 3, cx + 3, cy + 3);
                            g.DrawLine(glyph, cx + 3, cy - 3, cx - 3, cy + 3);
                        }
                    }
                }
            }
        }
    }
}
