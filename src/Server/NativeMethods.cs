using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    internal static class NativeMethods
    {
        public const int WM_NCLBUTTONDOWN = 0x00A1;
        public const int HTCAPTION = 2;

        [DllImport("user32.dll")]
        public static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        public static void BeginWindowDrag(IntPtr windowHandle)
        {
            ReleaseCapture();
            SendMessage(windowHandle, WM_NCLBUTTONDOWN, (IntPtr)HTCAPTION, IntPtr.Zero);
        }

        /// <summary>Asks DWM for rounded window corners on Windows 11; safely ignored on older systems.</summary>
        public static void TryEnableRoundedCorners(IntPtr windowHandle)
        {
            try
            {
                int preference = 2; // DWMWCP_ROUND
                DwmSetWindowAttribute(windowHandle, 33, ref preference, sizeof(int));
            }
            catch
            {
                // Older Windows versions do not support this attribute.
            }
        }
    }

    internal static class UiChrome
    {
        /// <summary>Applies a rounded region to a fixed-size borderless form or dialog.</summary>
        public static void ApplyRoundedRegion(Form form, int radius)
        {
            if (form == null || form.IsDisposed || form.WindowState == FormWindowState.Minimized) return;
            int width = form.Width;
            int height = form.Height;
            if (width <= 0 || height <= 0) return;
            using (GraphicsPath path = IconFactory.RoundedRect(new RectangleF(0f, 0f, width, height), radius))
            {
                Region old = form.Region;
                form.Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }
    }
}
