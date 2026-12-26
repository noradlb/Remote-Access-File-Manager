# Helper functions for driving the WinForms server UI during smoke tests.
Add-Type -AssemblyName UIAutomationClient
Add-Type -AssemblyName UIAutomationTypes

Add-Type @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

public static class RfmGui
{
    public delegate bool EnumProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, EnumProc cb, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindowEnabled(IntPtr h);
    [DllImport("user32.dll")] public static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT rect);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, string l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr SendMessage(IntPtr h, uint msg, IntPtr w, StringBuilder l);
    [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] public static extern IntPtr GetDlgItem(IntPtr h, int id);
    [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr h);
    [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT rect);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr hWnd, ref POINT point);
    [DllImport("user32.dll")] public static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);
    [DllImport("user32.dll")] public static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] private static extern IntPtr VirtualAllocEx(IntPtr process, IntPtr address, UIntPtr size, uint allocationType, uint protect);
    [DllImport("kernel32.dll")] private static extern bool VirtualFreeEx(IntPtr process, IntPtr address, UIntPtr size, uint freeType);
    [DllImport("kernel32.dll")] private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr read);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

    [StructLayout(LayoutKind.Sequential)]
    public struct POINT { public int X, Y; }

    /// <summary>Returns the center of a ListView row in client coordinates, or null if unavailable.</summary>
    public static int[] ListViewItemCenter(IntPtr listView, int index)
    {
        uint pid;
        GetWindowThreadProcessId(listView, out pid);
        IntPtr process = OpenProcess(0x0008 | 0x0010 | 0x0020, false, pid);
        if (process == IntPtr.Zero) return null;
        IntPtr remote = IntPtr.Zero;
        try
        {
            remote = VirtualAllocEx(process, IntPtr.Zero, (UIntPtr)32, 0x3000, 0x04);
            if (remote == IntPtr.Zero) return null;
            SendMessage(listView, 0x100E, (IntPtr)index, remote); // LVM_GETITEMRECT, LVIR_BOUNDS
            byte[] buffer = new byte[16];
            UIntPtr read;
            if (!ReadProcessMemory(process, remote, buffer, (UIntPtr)16, out read)) return null;
            int left = BitConverter.ToInt32(buffer, 0);
            int top = BitConverter.ToInt32(buffer, 4);
            int right = BitConverter.ToInt32(buffer, 8);
            int bottom = BitConverter.ToInt32(buffer, 12);
            if (right <= left || bottom <= top) return null;
            return new int[] { (left + right) / 2, (top + bottom) / 2, bottom - top };
        }
        finally
        {
            if (remote != IntPtr.Zero) VirtualFreeEx(process, remote, UIntPtr.Zero, 0x8000);
            CloseHandle(process);
        }
    }

    public static uint WindowPidAt(int x, int y)
    {
        POINT p = new POINT();
        p.X = x; p.Y = y;
        IntPtr h = WindowFromPoint(p);
        uint pid;
        GetWindowThreadProcessId(h, out pid);
        return pid;
    }

    public static void RealClick(IntPtr h, int x, int y, bool doubleClick)
    {
        POINT p = new POINT();
        p.X = x; p.Y = y;
        ClientToScreen(h, ref p);
        SetCursorPos(p.X, p.Y);
        System.Threading.Thread.Sleep(160);
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        System.Threading.Thread.Sleep(50);
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        if (doubleClick)
        {
            System.Threading.Thread.Sleep(100);
            mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
            System.Threading.Thread.Sleep(50);
            mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero);
        }
    }

    public static string Text(IntPtr h)
    {
        StringBuilder sb = new StringBuilder(1024);
        GetWindowText(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string Class(IntPtr h)
    {
        StringBuilder sb = new StringBuilder(512);
        GetClassName(h, sb, sb.Capacity);
        return sb.ToString();
    }

    public static string EditText(IntPtr h)
    {
        StringBuilder sb = new StringBuilder(4096);
        SendMessage(h, 0x000D, (IntPtr)sb.Capacity, sb); // WM_GETTEXT
        return sb.ToString();
    }

    public static int[] ClientSize(IntPtr h)
    {
        RECT r;
        GetClientRect(h, out r);
        return new int[] { r.Right - r.Left, r.Bottom - r.Top };
    }

    public static IntPtr[] TopWindows(uint pid)
    {
        List<IntPtr> list = new List<IntPtr>();
        EnumWindows(delegate(IntPtr h, IntPtr p)
        {
            uint owner;
            GetWindowThreadProcessId(h, out owner);
            if (owner == pid && IsWindowVisible(h)) list.Add(h);
            return true;
        }, IntPtr.Zero);
        return list.ToArray();
    }

    public static IntPtr[] Descendants(IntPtr parent)
    {
        List<IntPtr> list = new List<IntPtr>();
        EnumChildWindows(parent, delegate(IntPtr h, IntPtr p) { list.Add(h); return true; }, IntPtr.Zero);
        return list.ToArray();
    }

    public static IntPtr FindDescendant(IntPtr parent, string text, string classPart)
    {
        IntPtr[] all = Descendants(parent);
        for (int i = 0; i < all.Length; i++)
        {
            if (!string.IsNullOrEmpty(text) && Text(all[i]) != text) continue;
            if (!string.IsNullOrEmpty(classPart) && Class(all[i]).IndexOf(classPart, StringComparison.OrdinalIgnoreCase) < 0) continue;
            return all[i];
        }
        return IntPtr.Zero;
    }

    public static IntPtr FindDescendantByIdClass(IntPtr parent, int controlId, string classPart)
    {
        IntPtr[] all = Descendants(parent);
        for (int i = 0; i < all.Length; i++)
        {
            if (GetDlgCtrlID(all[i]) != controlId) continue;
            if (!string.IsNullOrEmpty(classPart) && Class(all[i]).IndexOf(classPart, StringComparison.OrdinalIgnoreCase) < 0) continue;
            return all[i];
        }
        return IntPtr.Zero;
    }

    public static IntPtr FindTop(uint pid, string titlePart, IntPtr exclude)
    {
        IntPtr[] all = TopWindows(pid);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] == exclude) continue;
            if (titlePart != null && Text(all[i]).IndexOf(titlePart, StringComparison.Ordinal) < 0) continue;
            return all[i];
        }
        return IntPtr.Zero;
    }

    public static void Click(IntPtr h)
    {
        PostMessage(h, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
    }

    public static void SetText(IntPtr h, string text)
    {
        SendMessage(h, 0x000C, IntPtr.Zero, text); // WM_SETTEXT
    }

    public static IntPtr MakeLParam(int x, int y)
    {
        return (IntPtr)((y << 16) | (x & 0xFFFF));
    }

    public static void ClickAt(IntPtr h, int x, int y)
    {
        IntPtr lp = MakeLParam(x, y);
        PostMessage(h, 0x0201, (IntPtr)1, lp); // WM_LBUTTONDOWN
        PostMessage(h, 0x0202, IntPtr.Zero, lp); // WM_LBUTTONUP
    }

    public static void DoubleClickAt(IntPtr h, int x, int y)
    {
        IntPtr lp = MakeLParam(x, y);
        PostMessage(h, 0x0203, (IntPtr)1, lp); // WM_LBUTTONDBLCLK
        PostMessage(h, 0x0202, IntPtr.Zero, lp); // WM_LBUTTONUP
    }
}
"@

function Wait-For([scriptblock]$Condition, [int]$TimeoutMs = 8000, [int]$IntervalMs = 150) {
    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    while ($sw.ElapsedMilliseconds -lt $TimeoutMs) {
        $result = & $Condition
        if ($result) { return $result }
        Start-Sleep -Milliseconds $IntervalMs
    }
    return $null
}

function Get-ServerPid {
    $server = Get-Process -Name FileManagerServer -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $server) { throw 'FileManagerServer.exe is not running.' }
    return [uint32]$server.Id
}

function Get-MainWindow([uint32]$ProcessId) {
    $server = Get-Process -Id $ProcessId
    return $server.MainWindowHandle
}

function Get-Buttons([IntPtr]$MainWindow) {
    $result = @{}
    foreach ($h in [RfmGui]::Descendants($MainWindow)) {
        if ([RfmGui]::Class($h) -like '*BUTTON*') {
            $t = [RfmGui]::Text($h)
            if ($t) { $result[$t] = $h }
        }
    }
    return $result
}

function Get-RemoteListView([IntPtr]$MainWindow) {
    foreach ($h in [RfmGui]::Descendants($MainWindow)) {
        if ([RfmGui]::Class($h) -like '*SysListView32*') { return $h }
    }
    return [IntPtr]::Zero
}

function Get-PathBox([IntPtr]$MainWindow) {
    foreach ($h in [RfmGui]::Descendants($MainWindow)) {
        if ([RfmGui]::Class($h) -like '*EDIT*') { return $h }
    }
    return [IntPtr]::Zero
}

function Get-ListViewCount([IntPtr]$ListView) {
    return [int][RfmGui]::SendMessage($ListView, 0x1004, [IntPtr]::Zero, [IntPtr]::Zero) # LVM_GETITEMCOUNT
}

function Get-AgentListBox([IntPtr]$MainWindow) {
    foreach ($h in [RfmGui]::Descendants($MainWindow)) {
        if ([RfmGui]::Class($h) -like '*LISTBOX*') { return $h }
    }
    return [IntPtr]::Zero
}

function Get-AgentCount([IntPtr]$MainWindow) {
    $lb = Get-AgentListBox $MainWindow
    if ($lb -eq [IntPtr]::Zero) { return 0 }
    return [int][RfmGui]::SendMessage($lb, 0x018B, [IntPtr]::Zero, [IntPtr]::Zero) # LB_GETCOUNT
}
