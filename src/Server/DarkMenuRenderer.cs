using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Color MenuBack = Color.FromArgb(17, 29, 54);
        private static readonly Color MenuBorder = Color.FromArgb(40, 60, 100);
        private static readonly Color MenuHover = Color.FromArgb(30, 50, 85);
        private static readonly Color SepColor = Color.FromArgb(40, 60, 100);

        public DarkMenuRenderer() : base(new DarkMenuColorTable()) { }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (SolidBrush brush = new SolidBrush(MenuBack))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (Pen pen = new Pen(MenuBorder))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
            }
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected) return;
            Rectangle rc = new Rectangle(2, 0, e.Item.Width - 4, e.Item.Height);
            using (SolidBrush brush = new SolidBrush(MenuHover))
            {
                e.Graphics.FillRectangle(brush, rc);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen pen = new Pen(SepColor))
            {
                e.Graphics.DrawLine(pen, 30, y, e.Item.Width - 10, y);
            }
        }

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e)
        {
            // Don't render the default image margin background
        }

        private sealed class DarkMenuColorTable : ProfessionalColorTable
        {
            public override Color MenuItemSelected { get { return MenuHover; } }
            public override Color MenuBorder { get { return DarkMenuRenderer.MenuBorder; } }
            public override Color MenuItemBorder { get { return Color.Transparent; } }
            public override Color ImageMarginGradientBegin { get { return MenuBack; } }
            public override Color ImageMarginGradientMiddle { get { return MenuBack; } }
            public override Color ImageMarginGradientEnd { get { return MenuBack; } }
            public override Color ToolStripDropDownBackground { get { return MenuBack; } }
            public override Color SeparatorDark { get { return SepColor; } }
            public override Color SeparatorLight { get { return Color.Transparent; } }
        }
    }
}
