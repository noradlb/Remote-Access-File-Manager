using System.Windows.Forms;

namespace RemoteFileManager.Server
{
    /// <summary>Dark, RTL message dialogs built from our own themed controls.</summary>
    internal static class UiDialogs
    {
        public static void ShowError(IWin32Window owner, string message)
        {
            DarkMessageDialog.ShowError(owner, message);
        }

        public static void ShowInfo(IWin32Window owner, string message, string title)
        {
            DarkMessageDialog.ShowInfo(owner, message, title);
        }

        public static bool ConfirmDelete(IWin32Window owner, string message)
        {
            return DarkMessageDialog.ConfirmDelete(owner, message);
        }

        public static bool ConfirmLocalOpen(IWin32Window owner, string fileName)
        {
            return DarkMessageDialog.ConfirmLocalOpen(owner, fileName);
        }
    }
}
