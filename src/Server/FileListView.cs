using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal sealed class FileListItem
    {
        public string Name = string.Empty;
        public string TypeText = string.Empty;
        public string SizeText = string.Empty;
        public string DateText = string.Empty;
        public int IconIndex;
        public object Tag;
    }

    internal sealed class FileListItemEventArgs : EventArgs
    {
        public FileListItem Item;
        public int Index;

        public FileListItemEventArgs(int index, FileListItem item)
        {
            Index = index;
            Item = item;
        }
    }

    /// <summary>
    /// Custom-drawn dark file list with a header, icons, hover/selection rows,
    /// keyboard navigation and a slim vertical scrollbar. It replaces the native
    /// ListView so the look stays consistent on every supported Windows version.
    /// </summary>
    internal sealed class FileListView : Control
    {
        private const int HeaderHeight = 40;
        private const int RowHeight = 38;
        private const int IconSize = 24;
        private const int TypeWidth = 112;
        private const int SizeWidth = 112;
        private const int DateWidth = 160;
        private const int NameLeftPadding = 12;
        private const int TextGap = 10;
        private const int ScrollbarWidth = 6;

        private readonly List<FileListItem> _items = new List<FileListItem>();
        private readonly Font _headerFont = new Font("Segoe UI", 9.25F, FontStyle.Regular);
        private readonly Font _bodyFont = new Font("Segoe UI", 10F, FontStyle.Regular);
        private readonly Font _emptyFont = new Font("Segoe UI", 10.5F, FontStyle.Regular);

        private int _selectedIndex = -1;
        private int _hoverIndex = -1;
        private int _scrollOffset;
        private string _emptyText = string.Empty;
        private bool _scrollbarHover;
        private bool _draggingScrollbar;
        private int _dragStartY;
        private int _dragStartOffset;
        private Rectangle _scrollTrackRect;
        private Rectangle _scrollThumbRect;

        public event EventHandler SelectedIndexChanged;
        public event EventHandler<FileListItemEventArgs> ItemClick;
        public event EventHandler<FileListItemEventArgs> ItemDoubleClick;
        public event EventHandler<FileListItemEventArgs> ItemRightClick;

        public string EmptyText
        {
            get { return _emptyText; }
            set
            {
                string text = value ?? string.Empty;
                if (_emptyText == text) return;
                _emptyText = text;
                Invalidate();
            }
        }

        public int SelectedIndex
        {
            get { return _selectedIndex; }
            set { SetSelectedIndex(value, true); }
        }

        public FileListItem SelectedItem
        {
            get { return (_selectedIndex >= 0 && _selectedIndex < _items.Count) ? _items[_selectedIndex] : null; }
        }

        public int ItemsCount
        {
            get { return _items.Count; }
        }

        private int BodyHeight
        {
            get { return Math.Max(0, ClientSize.Height - HeaderHeight - 1); }
        }

        private int TotalContentHeight
        {
            get { return _items.Count * RowHeight; }
        }

        private bool HasScrollbar
        {
            get { return TotalContentHeight > BodyHeight && BodyHeight > 0; }
        }

        private int MaxScroll
        {
            get { return Math.Max(0, TotalContentHeight - BodyHeight); }
        }

        private int BodyWidth
        {
            get
            {
                int width = ClientSize.Width - 1;
                if (HasScrollbar) width -= ScrollbarWidth + 6;
                return Math.Max(100, width);
            }
        }

        private int NameWidth
        {
            get { return Math.Max(150, BodyWidth - TypeWidth - SizeWidth - DateWidth); }
        }

        public FileListView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.StandardClick | ControlStyles.StandardDoubleClick |
                     ControlStyles.Selectable | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            BackColor = Color.FromArgb(10, 17, 34);
            Font = _bodyFont;
            Cursor = Cursors.Default;
            Margin = new Padding(0);
        }

        public void SetItems(List<FileListItem> items)
        {
            _items.Clear();
            if (items != null) _items.AddRange(items);
            _selectedIndex = -1;
            _hoverIndex = -1;
            _scrollOffset = 0;
            _draggingScrollbar = false;
            UpdateScrollMetrics();
            Invalidate();
            EventHandler handler = SelectedIndexChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public void ClearItems()
        {
            SetItems(null);
        }

        public void SelectByName(string name)
        {
            if (string.IsNullOrEmpty(name)) return;
            for (int i = 0; i < _items.Count; i++)
            {
                if (string.Equals(_items[i].Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    SelectedIndex = i;
                    return;
                }
            }
        }

        public void EnsureVisible(int index)
        {
            if (index < 0 || index >= _items.Count) return;
            int top = index * RowHeight;
            int bottom = top + RowHeight;
            if (top < _scrollOffset) _scrollOffset = top;
            else if (bottom > _scrollOffset + BodyHeight) _scrollOffset = bottom - BodyHeight;
            ClampScroll();
        }

        private void SetSelectedIndex(int index, bool raiseEvent)
        {
            if (index < -1 || index >= _items.Count) index = -1;
            if (_selectedIndex == index) return;
            _selectedIndex = index;
            if (index >= 0) EnsureVisible(index);
            Invalidate();
            if (raiseEvent)
            {
                EventHandler handler = SelectedIndexChanged;
                if (handler != null) handler(this, EventArgs.Empty);
            }
        }

        private int IndexAt(int y)
        {
            if (y < HeaderHeight || _items.Count == 0) return -1;
            int contentY = y - HeaderHeight + _scrollOffset;
            if (contentY < 0) return -1;
            int index = contentY / RowHeight;
            if (index < 0 || index >= _items.Count) return -1;
            return index;
        }

        private bool IsOnScrollbarArea(int x, int y)
        {
            if (!HasScrollbar) return false;
            return x >= ClientSize.Width - ScrollbarWidth - 8 && y >= HeaderHeight;
        }

        private void ClampScroll()
        {
            int max = MaxScroll;
            if (_scrollOffset < 0) _scrollOffset = 0;
            if (_scrollOffset > max) _scrollOffset = max;
        }

        private void ScrollBy(int delta)
        {
            if (delta == 0) return;
            _scrollOffset += delta;
            ClampScroll();
            UpdateHoverFromMouse();
            Invalidate();
        }

        private void UpdateHoverFromMouse()
        {
            Point cursor = PointToClient(Cursor.Position);
            if (!ClientRectangle.Contains(cursor))
            {
                SetHover(-1, false);
                return;
            }
            bool scrollbar = IsOnScrollbarArea(cursor.X, cursor.Y);
            int index = scrollbar ? -1 : IndexAt(cursor.Y);
            SetHover(index, scrollbar);
        }

        private void SetHover(int index, bool scrollbarHover)
        {
            if (_hoverIndex == index && _scrollbarHover == scrollbarHover) return;
            _hoverIndex = index;
            _scrollbarHover = scrollbarHover;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            ClampScroll();
            UpdateScrollMetrics();
            Invalidate();
        }

        private void UpdateScrollMetrics()
        {
            if (!HasScrollbar)
            {
                _scrollTrackRect = Rectangle.Empty;
                _scrollThumbRect = Rectangle.Empty;
                return;
            }
            int trackX = ClientSize.Width - ScrollbarWidth - 6;
            int trackY = HeaderHeight + 5;
            int trackHeight = Math.Max(10, BodyHeight - 10);
            _scrollTrackRect = new Rectangle(trackX, trackY, ScrollbarWidth, trackHeight);
            int thumbHeight = (int)Math.Round(trackHeight * (BodyHeight / (double)Math.Max(1, TotalContentHeight)));
            thumbHeight = Math.Max(30, Math.Min(trackHeight, thumbHeight));
            int max = MaxScroll;
            int thumbY = trackY;
            if (max > 0 && trackHeight > thumbHeight)
            {
                thumbY += (int)Math.Round((trackHeight - thumbHeight) * (_scrollOffset / (double)max));
            }
            _scrollThumbRect = new Rectangle(trackX, thumbY, ScrollbarWidth, thumbHeight);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_draggingScrollbar)
            {
                UpdateScrollMetrics();
                if (_scrollThumbRect.Height > 0 && _scrollTrackRect.Height > _scrollThumbRect.Height)
                {
                    double range = _scrollTrackRect.Height - _scrollThumbRect.Height;
                    int delta = e.Y - _dragStartY;
                    int offset = _dragStartOffset + (int)Math.Round(delta * (MaxScroll / range));
                    _scrollOffset = offset;
                    ClampScroll();
                    UpdateScrollMetrics();
                    Invalidate();
                }
                return;
            }
            bool scrollbar = IsOnScrollbarArea(e.X, e.Y);
            SetHover(scrollbar ? -1 : IndexAt(e.Y), scrollbar);
            Cursor = scrollbar ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!_draggingScrollbar)
            {
                SetHover(-1, false);
                Cursor = Cursors.Default;
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button == MouseButtons.Right)
            {
                Focus();
                int rightIndex = IndexAt(e.Y);
                if (rightIndex >= 0 && rightIndex != _selectedIndex) SetSelectedIndex(rightIndex, true);
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            Focus();
            UpdateScrollMetrics();
            if (IsOnScrollbarArea(e.X, e.Y) && HasScrollbar)
            {
                if (_scrollThumbRect.Contains(e.Location))
                {
                    _draggingScrollbar = true;
                    _dragStartY = e.Y;
                    _dragStartOffset = _scrollOffset;
                    Capture = true;
                }
                else
                {
                    ScrollBy(e.Y < _scrollThumbRect.Top ? -BodyHeight : BodyHeight);
                }
                return;
            }
            int index = IndexAt(e.Y);
            if (index != _selectedIndex) SetSelectedIndex(index, true);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (_draggingScrollbar)
            {
                _draggingScrollbar = false;
                Capture = false;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (e.Delta == 0 || !HasScrollbar) return;
            int steps = e.Delta / 120;
            if (steps == 0) steps = e.Delta > 0 ? 1 : -1;
            ScrollBy(-steps * 3 * RowHeight);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Right)
            {
                if (IsOnScrollbarArea(e.X, e.Y)) return;
                int index = IndexAt(e.Y);
                if (index >= 0)
                {
                    EventHandler<FileListItemEventArgs> handler = ItemRightClick;
                    if (handler != null) handler(this, new FileListItemEventArgs(index, _items[index]));
                }
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            if (IsOnScrollbarArea(e.X, e.Y)) return;
            int index2 = IndexAt(e.Y);
            if (index2 >= 0)
            {
                EventHandler<FileListItemEventArgs> handler2 = ItemClick;
                if (handler2 != null) handler2(this, new FileListItemEventArgs(index2, _items[index2]));
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            if (IsOnScrollbarArea(e.X, e.Y)) return;
            int index = IndexAt(e.Y);
            if (index < 0) return;
            SetSelectedIndex(index, true);
            EventHandler<FileListItemEventArgs> handler = ItemDoubleClick;
            if (handler != null) handler(this, new FileListItemEventArgs(index, _items[index]));
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Up || keyData == Keys.Down || keyData == Keys.Home || keyData == Keys.End ||
                keyData == Keys.PageUp || keyData == Keys.PageDown || keyData == Keys.Enter)
            {
                return true;
            }
            return base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (_items.Count == 0) return;
            int index = _selectedIndex;
            if (e.KeyCode == Keys.Down) index = index < 0 ? 0 : Math.Min(_items.Count - 1, index + 1);
            else if (e.KeyCode == Keys.Up) index = index < 0 ? 0 : Math.Max(0, index - 1);
            else if (e.KeyCode == Keys.Home) index = 0;
            else if (e.KeyCode == Keys.End) index = _items.Count - 1;
            else if (e.KeyCode == Keys.PageDown) index = Math.Min(_items.Count - 1, Math.Max(0, index) + Math.Max(1, BodyHeight / RowHeight));
            else if (e.KeyCode == Keys.PageUp) index = Math.Max(0, (index < 0 ? 0 : index) - Math.Max(1, BodyHeight / RowHeight));
            else if (e.KeyCode == Keys.Enter && _selectedIndex >= 0)
            {
                EventHandler<FileListItemEventArgs> handler = ItemDoubleClick;
                if (handler != null) handler(this, new FileListItemEventArgs(_selectedIndex, _items[_selectedIndex]));
                e.Handled = true;
                return;
            }
            else
            {
                return;
            }
            SetSelectedIndex(index, true);
            e.Handled = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : UiTheme.Background);
            if (Width < 10 || Height < 10) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            UpdateScrollMetrics();
            RectangleF outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            int bodyWidth = BodyWidth;
            int nameWidth = NameWidth;

            using (GraphicsPath path = IconFactory.RoundedRect(outer, 16f))
            {
                GraphicsState state = g.Save();
                g.SetClip(path, CombineMode.Replace);

                // Header background.
                using (SolidBrush headerBrush = new SolidBrush(Color.FromArgb(13, 23, 46)))
                {
                    g.FillRectangle(headerBrush, 0, 0, Width, HeaderHeight);
                }
                using (Pen separator = new Pen(Color.FromArgb(24, 38, 66), 1f))
                {
                    g.DrawLine(separator, 0, HeaderHeight - 0.5f, Width, HeaderHeight - 0.5f);
                }

                Color headerColor = Color.FromArgb(143, 164, 198);
                int nameTextX = 1 + NameLeftPadding + IconSize + TextGap;
                TextRenderer.DrawText(g, "الاسم", _headerFont,
                    new Rectangle(nameTextX, 0, Math.Max(20, nameWidth - (nameTextX - 1) - 8), HeaderHeight),
                    headerColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                    TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int typeX = 1 + nameWidth;
                TextRenderer.DrawText(g, "النوع", _headerFont, new Rectangle(typeX, 0, TypeWidth, HeaderHeight),
                    headerColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int sizeX = typeX + TypeWidth;
                TextRenderer.DrawText(g, "الحجم", _headerFont, new Rectangle(sizeX, 0, SizeWidth, HeaderHeight),
                    headerColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                int dateX = sizeX + SizeWidth;
                TextRenderer.DrawText(g, "آخر تعديل", _headerFont, new Rectangle(dateX, 0, DateWidth, HeaderHeight),
                    headerColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);

                // Body background.
                using (SolidBrush bodyBrush = new SolidBrush(Color.FromArgb(10, 17, 34)))
                {
                    g.FillRectangle(bodyBrush, 0, HeaderHeight, Width, Height - HeaderHeight);
                }

                if (_items.Count == 0)
                {
                    if (!string.IsNullOrEmpty(_emptyText))
                    {
                        Rectangle emptyRect = new Rectangle(24, HeaderHeight + 8, Math.Max(40, bodyWidth - 40), Math.Max(20, BodyHeight - 16));
                        TextRenderer.DrawText(g, _emptyText, _emptyFont, emptyRect, Color.FromArgb(100, 116, 139),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak |
                            TextFormatFlags.RightToLeft | TextFormatFlags.NoPrefix);
                    }
                }
                else
                {
                    int first = Math.Max(0, _scrollOffset / RowHeight);
                    int last = Math.Min(_items.Count - 1, (_scrollOffset + BodyHeight) / RowHeight + 1);
                    for (int i = first; i <= last; i++)
                    {
                        FileListItem item = _items[i];
                        int rowTop = HeaderHeight + i * RowHeight - _scrollOffset;
                        Rectangle rowRect = new Rectangle(1, rowTop, bodyWidth, RowHeight);
                        bool selected = i == _selectedIndex;
                        Color rowBack = selected
                            ? Color.FromArgb(30, 58, 110)
                            : (i == _hoverIndex ? Color.FromArgb(19, 34, 64)
                                : (i % 2 == 0 ? Color.FromArgb(10, 17, 34) : Color.FromArgb(12, 21, 40)));
                        using (SolidBrush rowBrush = new SolidBrush(rowBack))
                        {
                            g.FillRectangle(rowBrush, rowRect);
                        }
                        if (selected)
                        {
                            using (SolidBrush accent = new SolidBrush(UiTheme.Cyan))
                            {
                                g.FillRectangle(accent, 4, rowTop + 10, 3, RowHeight - 20);
                            }
                        }

                        int iconKind = Math.Max(0, Math.Min(IconFactory.FileIconCount - 1, item.IconIndex));
                        Bitmap icon = IconFactory.GetFileIcon((FileIconKind)iconKind);
                        g.DrawImage(icon, 1 + NameLeftPadding + (selected ? 2 : 0), rowTop + (RowHeight - IconSize) / 2, IconSize, IconSize);

                        Color nameColor = selected ? Color.White : Color.FromArgb(233, 238, 247);
                        Color subColor = selected ? Color.FromArgb(215, 228, 250) : Color.FromArgb(158, 175, 203);
                        TextRenderer.DrawText(g, item.Name, _bodyFont,
                            new Rectangle(nameTextX + (selected ? 2 : 0), rowTop, Math.Max(20, nameWidth - nameTextX - 6), RowHeight),
                            nameColor, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, item.TypeText, _bodyFont, new Rectangle(typeX, rowTop, TypeWidth, RowHeight),
                            subColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, item.SizeText, _bodyFont,
                            new Rectangle(sizeX, rowTop, SizeWidth - 14, RowHeight),
                            subColor, TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        TextRenderer.DrawText(g, item.DateText, _bodyFont, new Rectangle(dateX, rowTop, DateWidth, RowHeight),
                            subColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                    }
                }

                g.Restore(state);

                using (Pen border = new Pen(Color.FromArgb(34, 50, 82), 1f))
                {
                    g.DrawPath(border, path);
                }
            }

            // Slim custom scrollbar.
            if (HasScrollbar && !_scrollThumbRect.IsEmpty)
            {
                using (GraphicsPath trackPath = IconFactory.RoundedRect(_scrollTrackRect, ScrollbarWidth / 2f))
                using (SolidBrush trackBrush = new SolidBrush(Color.FromArgb(15, 26, 48)))
                {
                    g.FillPath(trackBrush, trackPath);
                }
                Color thumbColor = (_draggingScrollbar || _scrollbarHover) ? Color.FromArgb(65, 98, 158) : Color.FromArgb(45, 70, 116);
                using (GraphicsPath thumbPath = IconFactory.RoundedRect(_scrollThumbRect, ScrollbarWidth / 2f))
                using (SolidBrush thumbBrush = new SolidBrush(thumbColor))
                {
                    g.FillPath(thumbBrush, thumbPath);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _headerFont.Dispose();
                _bodyFont.Dispose();
                _emptyFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
