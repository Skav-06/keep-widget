using System.Runtime.InteropServices;

namespace KeepWidget;

static partial class Native
{
    public const int WM_WINDOWPOSCHANGING = 0x0046, WM_NCHITTEST = 0x0084, WM_NCRBUTTONUP = 0x00A5, WM_SIZING = 0x0214,
        WM_MOVING = 0x0216, WM_HOTKEY = 0x0312;
    public const int CS_DROPSHADOW = 0x00020000, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x00040000;
    public const int WMSZ_LEFT = 1, WMSZ_RIGHT = 2, WMSZ_TOP = 3, WMSZ_TOPLEFT = 4, WMSZ_TOPRIGHT = 5, WMSZ_BOTTOM = 6,
        WMSZ_BOTTOMLEFT = 7, WMSZ_BOTTOMRIGHT = 8;
    const int WS_MINIMIZEBOX = 0x00020000, WS_EX_TOPMOST = 0x8, GWL_STYLE = -16, GWL_EXSTYLE = -20;
    const int VK_LBUTTON = 0x01, VK_RBUTTON = 0x02;
    const uint GA_ROOT = 2;
    public const int HTCLIENT = 1, HTCAPTION = 2, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12, HTTOPLEFT = 13,
        HTTOPRIGHT = 14, HTBOTTOM = 15, HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;
    public const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
    public const uint MOD_ALT = 0x1, MOD_CONTROL = 0x2, MOD_NOREPEAT = 0x4000;
    public const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_SYSTEM_MINIMIZESTART = 0x16, EVENT_SYSTEM_MINIMIZEEND = 0x17, WINEVENT_OUTOFCONTEXT = 0;
    public static readonly IntPtr HWND_BOTTOM = 1, HWND_TOPMOST = -1, HWND_NOTOPMOST = -2;
    const uint GW_HWNDNEXT = 2, GW_HWNDPREV = 3;

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPOS
    {
        public IntPtr hwnd, hwndInsertAfter;
        public int x, y, cx, cy;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct POINT { public int X, Y; }

    public delegate void WinEventProc(IntPtr hook, uint eventType, IntPtr hWnd, int obj, int child, uint thread, uint time);

    [LibraryImport("user32.dll")]
    public static partial IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint process, uint thread, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnhookWinEvent(IntPtr hook);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool UnregisterHotKey(IntPtr hWnd, int id);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(IntPtr hWnd);

    [LibraryImport("user32.dll")]
    public static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AllowSetForegroundWindow(int processId);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsIconic(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(IntPtr hWnd, int index);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    public static partial uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial IntPtr FindWindow(string? className, string? title);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetWindow(IntPtr hWnd, uint command);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsWindowVisible(IntPtr hWnd);

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassName(IntPtr hWnd, [Out] char[] name, int max);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(IntPtr hWnd, int attribute, ref int value, int size);

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmGetWindowAttribute(IntPtr hWnd, int attribute, out int value, int size);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetCursorPos(out POINT point);

    [LibraryImport("user32.dll")]
    private static partial IntPtr WindowFromPoint(POINT point);

    [LibraryImport("user32.dll")]
    private static partial IntPtr GetAncestor(IntPtr hWnd, uint flags);

    public static string ClassName(IntPtr hWnd)
    {
        var name = new char[128];
        return new string(name, 0, GetClassName(hWnd, name, name.Length));
    }

    public static void RoundCorners(IntPtr hWnd)
    {
        int round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hWnd, 33, ref round, sizeof(int)); // DWMWA_WINDOW_CORNER_PREFERENCE
    }

    public static void Reorder(IntPtr hWnd, IntPtr after) =>
        SetWindowPos(hWnd, after, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

    /// <summary>Gives the keyboard back to a window, if it's still open and on screen.</summary>
    public static void ReturnFocus(IntPtr hWnd)
    {
        if (IsWindowVisible(hWnd) && !IsIconic(hWnd)) SetForegroundWindow(hWnd);
    }

    /// <summary>
    /// True during Show Desktop, which lifts the desktop window over every other window. Bringing an app back doesn't
    /// always drop it again: it can stay up just under that app, so an app above it means Show Desktop is over.
    /// </summary>
    public static bool IsDesktopLifted()
    {
        var desktop = FindWindow("Progman", null);
        if (desktop == 0) return false;

        bool lifted = false;
        for (var h = GetWindow(desktop, GW_HWNDNEXT); h != 0 && !lifted; h = GetWindow(h, GW_HWNDNEXT))
            lifted = IsWindowVisible(h) && !IsOwn(h);
        if (!lifted) return false;

        for (var h = GetWindow(desktop, GW_HWNDPREV); h != 0; h = GetWindow(h, GW_HWNDPREV))
            if (IsOpenApp(h)) return false;
        return true;
    }

    /// <summary>Puts a window directly above the desktop window, which isn't always at the bottom of the stack.</summary>
    public static void SendToDesktop(IntPtr hWnd)
    {
        var desktop = FindWindow("Progman", null);
        var above = desktop == 0 ? 0 : GetWindow(desktop, GW_HWNDPREV);
        // Go above other widgets already sitting there, or overlapping widgets would swap places on every call.
        while (above != 0 && above != hWnd && IsOwn(above)) above = GetWindow(above, GW_HWNDPREV);
        if (above == 0) Reorder(hWnd, HWND_BOTTOM);
        else if (above == hWnd || IsTopmost(above)) Reorder(hWnd, HWND_NOTOPMOST);
        else Reorder(hWnd, above);
    }

    public static bool IsTopmost(IntPtr hWnd) => (GetWindowLongPtr(hWnd, GWL_EXSTYLE) & WS_EX_TOPMOST) != 0;

    /// <summary>
    /// True when a window sits on the desktop: the desktop window is somewhere below it, with no app in between.
    /// Things Windows moves on its own can break either half, so widgets check this regularly.
    /// </summary>
    public static bool IsOnDesktop(IntPtr hWnd)
    {
        var desktop = FindWindow("Progman", null);
        if (desktop == 0) return true;
        for (var h = GetWindow(hWnd, GW_HWNDNEXT); h != 0; h = GetWindow(h, GW_HWNDNEXT))
        {
            if (h == desktop) return true;
            if (IsOpenApp(h)) return false;
        }
        return false;
    }

    public static bool IsMouseDown() => ((GetAsyncKeyState(VK_LBUTTON) | GetAsyncKeyState(VK_RBUTTON)) & 0x8000) != 0;

    public static IntPtr WindowUnderCursor() => GetCursorPos(out var p) ? GetAncestor(WindowFromPoint(p), GA_ROOT) : 0;

    static bool IsOwn(IntPtr hWnd)
    {
        GetWindowThreadProcessId(hWnd, out uint process);
        return process == Environment.ProcessId;
    }

    // What Show Desktop would have minimized. Cloaked windows are on another virtual desktop.
    static bool IsOpenApp(IntPtr hWnd)
    {
        if (!IsWindowVisible(hWnd) || IsIconic(hWnd) || IsOwn(hWnd)) return false;
        if ((GetWindowLongPtr(hWnd, GWL_STYLE) & WS_MINIMIZEBOX) == 0) return false;
        return DwmGetWindowAttribute(hWnd, 14, out int cloaked, sizeof(int)) != 0 || cloaked == 0; // DWMWA_CLOAKED
    }
}
