using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace KeepWidget;

/// <summary>The tray icon, the WebView profile every widget shares, and where widgets sit among other windows.</summary>
sealed class WidgetApp : ApplicationContext
{
    const int HotkeyId = 0x4B57;

    // Edge features that a single-site notes window has no use for.
    const string BrowserArgs =
        "--disable-background-networking --disable-component-update --disable-breakpad --disable-sync " +
        "--disable-default-apps --no-first-run --renderer-process-limit=1 " +
        "--disable-features=Translate,msSmartScreenProtection,AutofillServerCommunication," +
        "msEdgeShoppingAssistant,msImplicitSignin,msWebOOUI,msPdfOOUI";

    // The shell's own surfaces. These coming forward doesn't mean the user went back to an app.
    static readonly HashSet<string> ShellClasses = new()
    {
        "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "Windows.UI.Core.CoreWindow", "XamlExplorerHostIslandWindow", "ForegroundStaging", "#32768",
    };

    readonly Settings _settings;
    readonly SynchronizationContext _ui;
    readonly List<WidgetForm> _widgets = new();
    readonly NotifyIcon _tray = new();
    readonly Font _boldMenuFont = new(SystemFonts.MenuFont ?? Control.DefaultFont, FontStyle.Bold);
    readonly HotkeyWindow _hotkey;
    readonly Native.WinEventProc _windowEvents; // the hooks call back through this, so it has to stay referenced
    readonly IntPtr _foregroundHook, _minimizeHook;
    readonly System.Windows.Forms.Timer _desktopTimer = new() { Interval = 100 };
    readonly System.Windows.Forms.Timer _levelTimer = new() { Interval = 1000 };
    Task<CoreWebView2Environment?>? _webEnvironment;
    IntPtr _lastApp = Native.GetForegroundWindow();
    int _desktopChecks;

    /// <summary>Show Desktop is active, so widgets have to sit above the desktop window to stay visible.</summary>
    public bool DesktopShown { get; private set; }

    /// <summary>The hotkey or tray icon has brought the widgets in front of everything for a moment.</summary>
    public bool Peeking { get; private set; }

    public WidgetApp(Settings settings)
    {
        _settings = settings;
        BuildTray();
        _ui = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();

        _hotkey = new HotkeyWindow(Peek);
        _windowEvents = (_, eventType, hWnd, _, _, _, _) => OnWindowEvent(eventType, hWnd);
        _foregroundHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_FOREGROUND, Native.EVENT_SYSTEM_FOREGROUND,
            0, _windowEvents, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        _minimizeHook = Native.SetWinEventHook(Native.EVENT_SYSTEM_MINIMIZESTART, Native.EVENT_SYSTEM_MINIMIZEEND,
            0, _windowEvents, 0, 0, Native.WINEVENT_OUTOFCONTEXT);
        _desktopTimer.Tick += (_, _) => FollowDesktop();
        // Windows sometimes moves things around a widget without any event to say so, so check once a second.
        _levelTimer.Tick += (_, _) =>
        {
            foreach (var widget in _widgets) widget.KeepLevel();
        };
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        if (_settings.Widgets.Count == 0) _settings.Widgets.Add(new WidgetState());
        foreach (var state in _settings.Widgets) Open(state);
        _desktopTimer.Start(); // Show Desktop may already be on
        _levelTimer.Start();
    }

    public void Post(Action action) => _ui.Post(_ => action(), null);

    public void Save() => _settings.Save();

    public bool SnapToGrid
    {
        get => _settings.SnapToGrid;
        set
        {
            _settings.SnapToGrid = value;
            Save();
        }
    }

    // A page left open through a long sleep can go stale without showing it, so start it afresh on wake.
    void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode != PowerModes.Resume) return;
        Post(() =>
        {
            foreach (var widget in _widgets) widget.Reload();
        });
    }

    public Task<CoreWebView2Environment?> WebEnvironment => _webEnvironment ??= CreateWebEnvironmentAsync();

    async Task<CoreWebView2Environment?> CreateWebEnvironmentAsync()
    {
        try
        {
            var options = new CoreWebView2EnvironmentOptions(BrowserArgs) { AreBrowserExtensionsEnabled = false };
            return await CoreWebView2Environment.CreateAsync(null, Path.Combine(Settings.DataDir, "web"), options);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show("KeepWidget needs the Microsoft Edge WebView2 Runtime.\n\nGet it from https://go.microsoft.com/fwlink/p/?LinkId=2124703",
                "KeepWidget", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Quit();
            return null;
        }
    }

    // ---- Widgets ----

    void Open(WidgetState state)
    {
        var widget = new WidgetForm(this, state, _widgets.Count);
        _widgets.Add(widget);
        widget.Show();
    }

    public void AddWidget(WidgetForm? beside = null)
    {
        var state = new WidgetState();
        if ((beside ?? _widgets.LastOrDefault()) is { } widget)
            state.Window = NextTo(widget.Bounds, SnapToGrid ? widget.GridCell : 16); // one grid cell apart keeps it on the grid
        _settings.Widgets.Add(state);
        Open(state);
        Save();
    }

    // The nearest free spot in the same row, otherwise stepped down so a new note can't hide behind an old one.
    int[] NextTo(Rectangle b, int gap)
    {
        var area = Screen.FromRectangle(b).WorkingArea;
        int stride = b.Width + gap;
        for (int step = 1; step * stride < area.Width; step++)
        {
            foreach (int x in new[] { b.Left - step * stride, b.Left + step * stride })
            {
                var spot = new Rectangle(x, b.Top, b.Width, b.Height);
                if (x >= area.Left && spot.Right <= area.Right && !_widgets.Any(w => w.Bounds.IntersectsWith(spot)))
                    return [spot.X, spot.Y, spot.Width, spot.Height];
            }
        }
        int shift = 48 * _widgets.Count;
        return [Math.Max(area.Left, Math.Min(b.Left + shift, area.Right - b.Width)),
                Math.Max(area.Top, Math.Min(b.Top + shift, area.Bottom - b.Height)), b.Width, b.Height];
    }

    public void Remove(WidgetForm widget)
    {
        _widgets.Remove(widget);
        _settings.Widgets.Remove(widget.State);
        Save();
    }

    public void Quit()
    {
        _desktopTimer.Stop();
        Save();
        _tray.Visible = false;
        foreach (var widget in _widgets.ToArray()) widget.Shutdown();
        ExitThread();
    }

    // ---- Where widgets sit ----

    /// <summary>Bring every widget in front until the user goes back to an app, or send them back down.</summary>
    public void Peek()
    {
        if (Peeking)
        {
            ReturnToApp();
            return;
        }
        Peeking = true;
        foreach (var widget in _widgets) widget.CallForward();
        ApplyLevels();
        if (_widgets.Count > 0) Native.SetForegroundWindow(_widgets[^1].Handle);
        _desktopChecks = 0;
        _desktopTimer.Start(); // watches for a click outside the widgets
    }

    /// <summary>What launching the app again does: always show, never hide.</summary>
    public void BringForward()
    {
        if (!Peeking) Peek();
    }

    /// <summary>Widgets go back down, and whichever app had the keyboard gets it back rather than a widget nobody can see.</summary>
    public void ReturnToApp()
    {
        Peeking = false;
        ApplyLevels();
        Native.ReturnFocus(_lastApp);
    }

    void ApplyLevels()
    {
        foreach (var widget in _widgets) widget.ApplyLevel();
    }

    void OnWindowEvent(uint eventType, IntPtr hWnd)
    {
        // Show Desktop lifts the desktop a moment after these fire, so keep looking for a little while.
        _desktopChecks = 0;
        _desktopTimer.Start();

        if (eventType != Native.EVENT_SYSTEM_FOREGROUND || hWnd == 0 || IsOurs(hWnd)) return;
        string cls = Native.ClassName(hWnd);
        if (ShellClasses.Contains(cls)) return;
        if (cls is not ("Progman" or "WorkerW")) _lastApp = hWnd;
        if (!Peeking) return;
        Peeking = false;
        ApplyLevels();
    }

    // Widgets stay above the desktop window wherever it goes: lifted with it during Show Desktop,
    // and back under every app as soon as one comes forward. The foreground check catches apps
    // the desktop check can't see, like borderless games with no minimize box.
    void FollowDesktop()
    {
        // A click outside the widgets ends a peek. Focus changing usually says so first, but not when the widgets
        // never got the focus, and then they'd stay over the app the user clicked back into.
        if (Peeking && Native.IsMouseDown() && Native.WindowUnderCursor() is var under && under != 0
            && !IsOurs(under) && !ShellClasses.Contains(Native.ClassName(under)))
        {
            Peeking = false;
            ApplyLevels();
        }

        bool appInFront = Native.GetForegroundWindow() == _lastApp && !Native.IsIconic(_lastApp);
        bool lifted = !appInFront && Native.IsDesktopLifted();
        if (lifted != DesktopShown)
        {
            DesktopShown = lifted;
            ApplyLevels();
        }
        // Keeps watching for as long as Show Desktop or a peek lasts: an app can appear in front without any event.
        if (++_desktopChecks < 20 || DesktopShown || Peeking) return;
        _desktopTimer.Stop();
        ApplyLevels(); // windows have settled, and the desktop may have sunk away from under a widget
    }

    // Widgets, their menus, and right-click menus inside the page, which belong to the browser process.
    // A window already gone by the time its event arrives has no process, and isn't an app to go back to either.
    static bool IsOurs(IntPtr hWnd)
    {
        Native.GetWindowThreadProcessId(hWnd, out uint pid);
        if (pid == 0 || pid == Environment.ProcessId) return true;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            return process.ProcessName == "msedgewebview2";
        }
        catch { return false; }
    }

    // ---- Tray ----

    void BuildTray()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("Bring widgets to front", null, (_, _) => Peek())
        {
            Font = _boldMenuFont,
            ShortcutKeyDisplayString = "Ctrl+Alt+K",
        });
        menu.Items.Add("Add a note", null, (_, _) => AddWidget());
        menu.Items.Add(new ToolStripSeparator());
        var autostart = new ToolStripMenuItem("Start with Windows", null, (_, _) => Autostart.Enabled = !Autostart.Enabled);
        menu.Items.Add(autostart);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Quit", null, (_, _) => Quit());
        menu.Opening += (_, _) => autostart.Checked = Autostart.Enabled;
        Menus.MakeDark(menu);

        using var stream = typeof(WidgetApp).Assembly.GetManifestResourceStream("KeepWidget.app.ico")!;
        _tray.Icon = new Icon(stream, 32, 32);
        _tray.Text = "KeepWidget";
        _tray.ContextMenuStrip = menu;
        _tray.Visible = true;
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) Peek();
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            Native.UnhookWinEvent(_foregroundHook);
            Native.UnhookWinEvent(_minimizeHook);
            _hotkey.Dispose();
            _desktopTimer.Dispose();
            _levelTimer.Dispose();
            _tray.Dispose();
            _boldMenuFont.Dispose();
        }
        base.Dispose(disposing);
    }

    sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        readonly Action _pressed;

        public HotkeyWindow(Action pressed)
        {
            _pressed = pressed;
            CreateHandle(new CreateParams());
            Native.RegisterHotKey(Handle, HotkeyId, Native.MOD_CONTROL | Native.MOD_ALT | Native.MOD_NOREPEAT, (uint)Keys.K);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY) _pressed();
            else base.WndProc(ref m);
        }

        public void Dispose()
        {
            Native.UnregisterHotKey(Handle, HotkeyId);
            DestroyHandle();
        }
    }
}
