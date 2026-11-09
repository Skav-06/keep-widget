using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KeepWidget;

/// <summary>One note on the desktop: a frameless window around the real Keep page.</summary>
sealed class WidgetForm : Form
{
    const string Home = "https://keep.google.com/";
    const int Grip = 6, BarHeight = 40, ButtonSize = 28, GridSize = 20;

    static readonly Color DarkNote = Color.FromArgb(32, 33, 36), LightText = Color.FromArgb(232, 234, 237); // Keep's dark theme
    static readonly string Script = LoadScript();

    readonly WidgetApp _app;
    readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    readonly Label _menuButton = new() { Text = "", TextAlign = ContentAlignment.MiddleCenter, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    readonly Label _minimizeButton = new() { Text = "", TextAlign = ContentAlignment.MiddleCenter, Anchor = AnchorStyles.Top | AnchorStyles.Right, Visible = false };
    readonly Label _addButton = new() { Text = "", TextAlign = ContentAlignment.MiddleCenter, Anchor = AnchorStyles.Top | AnchorStyles.Right };
    readonly ContextMenuStrip _menu = new();
    Font _titleFont = DefaultFont;
    bool _webStarted, _signingIn, _zLocked, _closing, _tucked;

    public WidgetState State { get; }

    public WidgetForm(WidgetApp app, WidgetState state, int index)
    {
        _app = app;
        State = state;

        Text = "KeepWidget";
        FormBorderStyle = FormBorderStyle.None;
        MaximizeBox = MinimizeBox = false;
        DoubleBuffered = true;
        BackColor = DarkNote;
        ForeColor = LightText;
        _web.DefaultBackgroundColor = BackColor;

        StartPosition = FormStartPosition.Manual;
        if (state.Window is [var x, var y, var w, var h] &&
            Screen.AllScreens.Any(s => s.WorkingArea.IntersectsWith(new Rectangle(x, y, w, h))))
        {
            Bounds = new Rectangle(x, y, w, h);
        }
        else
        {
            var area = Screen.PrimaryScreen!.WorkingArea;
            int width = Px(420), gap = Px(24);
            Bounds = new Rectangle(Math.Max(area.X, area.Right - (width + gap) * (index + 1)), area.Y + gap,
                width, Math.Min(Px(680), area.Height - gap * 2));
        }

        _menuButton.Click += (_, _) => _menu.Show(_menuButton, new Point(0, _menuButton.Height));
        _minimizeButton.Click += (_, _) => Minimize();
        _addButton.Click += (_, _) => _app.AddWidget(this);

        Controls.Add(_web);
        foreach (var button in new[] { _menuButton, _addButton, _minimizeButton })
        {
            button.MouseEnter += (_, _) => button.ForeColor = ForeColor;
            button.MouseLeave += (_, _) => button.ForeColor = DimColor;
            Controls.Add(button);
            button.BringToFront();
        }
        LayoutChrome();
        BuildMenu();
    }

    int Px(int value) => value * DeviceDpi / 96;

    public int GridCell => Px(GridSize);

    bool NeedsAttention => _signingIn || State.Note == null;

    bool OverApps => !_tucked && (State.OnTop || NeedsAttention || _app.Peeking);

    bool Front => OverApps || _app.DesktopShown;

    string Heading => _signingIn ? "Sign in to Google Keep"
        : State.Note == null ? "Click a note to put it here"
        : State.Title ?? "";

    string Target => State.Note == null ? Home : new Uri(new Uri(Home), State.Note).AbsoluteUri;

    Color DimColor => Color.FromArgb((ForeColor.R + BackColor.R) / 2, (ForeColor.G + BackColor.G) / 2, (ForeColor.B + BackColor.B) / 2);

    // ---- WebView ----

    static string LoadScript()
    {
        using var stream = typeof(WidgetForm).Assembly.GetManifestResourceStream("KeepWidget.keep.js")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    async Task StartWebAsync()
    {
        var env = await _app.WebEnvironment;
        if (env == null || IsDisposed) return;
        await _web.EnsureCoreWebView2Async(env);

        var core = _web.CoreWebView2;
        var s = core.Settings;
        s.AreDevToolsEnabled = false;
        s.IsStatusBarEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        core.Profile.PreferredColorScheme = CoreWebView2PreferredColorScheme.Dark;

        core.NewWindowRequested += (_, e) => { e.Handled = true; OpenExternal(e.Uri); };
        core.NavigationStarting += (_, e) =>
        {
            if (IsGoogle(e.Uri)) return;
            e.Cancel = true;
            OpenExternal(e.Uri);
        };
        core.SourceChanged += (_, _) => OnPageChanged(core.Source);
        core.NavigationCompleted += async (_, e) =>
        {
            // The network usually isn't up yet when Windows starts us at login.
            if (e.IsSuccess || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
            await Task.Delay(15000);
            if (!IsDisposed) core.Navigate(Target);
        };
        core.WebMessageReceived += OnWebMessage;
        core.ProcessFailed += (_, e) =>
        {
            if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited
                or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive)
                core.Reload();
        };

        await core.AddScriptToExecuteOnDocumentCreatedAsync(Script);
        UseMemoryLevel();
        _web.ZoomFactor = State.Zoom;
        _web.ZoomFactorChanged += (_, _) =>
        {
            State.Zoom = _web.ZoomFactor;
            _app.Save();
        };
        core.Navigate(Target);
    }

    void OnPageChanged(string url)
    {
        bool signingIn = !url.StartsWith(Home);
        if (signingIn == _signingIn) return;
        _signingIn = signingIn;
        Invalidate();
        ApplyLevel();
        if (signingIn && !_tucked) Activate();
    }

    void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(Home)) return;
        using var doc = JsonDocument.Parse(e.WebMessageAsJson);
        var message = doc.RootElement;
        switch (message.GetProperty("type").GetString())
        {
            case "ready":
                SendNote();
                break;
            case "picked":
                State.Note = message.GetProperty("note").GetString();
                _tucked = false;
                _app.Save();
                ApplyLevel();
                break;
            case "note":
                ShowNoteInfo(message.GetProperty("title").GetString(), message.GetProperty("color").GetString());
                break;
            case "missing":
                ChangeNote(quietly: true); // deleted from elsewhere, and the user may be busy in another app
                break;
        }
    }

    void SendNote() => _web.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { note = State.Note }));

    public void Reload() => _web.CoreWebView2?.Reload();

    // A widget spends nearly all its time just sitting there, so it only gets full memory while in use.
    void UseMemoryLevel()
    {
        if (_web.CoreWebView2 is { } core)
            core.MemoryUsageTargetLevel = ActiveForm == this ? CoreWebView2MemoryUsageTargetLevel.Normal : CoreWebView2MemoryUsageTargetLevel.Low;
    }

    void ShowNoteInfo(string? title, string? color)
    {
        if (title != State.Title)
        {
            State.Title = title;
            _app.Save();
        }
        if (ParseColor(color) is { } background) UseBackground(background);
        Invalidate();
    }

    void UseBackground(Color background)
    {
        if (background == BackColor) return;
        BackColor = background;
        _web.DefaultBackgroundColor = background;
        ForeColor = background.GetBrightness() > 0.55f ? DarkNote : LightText;
        _menuButton.ForeColor = _addButton.ForeColor = _minimizeButton.ForeColor = DimColor;
    }

    static Color? ParseColor(string? css)
    {
        var parts = css?.Split(new[] { '(', ')', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries);
        return parts is ["rgb", var r, var g, var b] ? Color.FromArgb(int.Parse(r), int.Parse(g), int.Parse(b)) : null;
    }

    static bool IsGoogle(string uri)
    {
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u)) return true;
        if (u.Scheme is "about" or "blob" or "data") return true;
        return u.Scheme == "https" &&
               (u.Host.EndsWith(".google.com") || u.Host.StartsWith("accounts.google.") || u.Host == "accounts.youtube.com");
    }

    static void OpenExternal(string uri)
    {
        if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" or "mailto" or "tel")
            Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
    }

    // ---- Menu ----

    void BuildMenu()
    {
        var onTop = new ToolStripMenuItem("Keep on top", null, (_, _) =>
        {
            State.OnTop = !State.OnTop;
            _tucked = false;
            _app.Save();
            ApplyLevel();
        });
        var autostart = new ToolStripMenuItem("Start with Windows", null, (_, _) => Autostart.Enabled = !Autostart.Enabled);
        var snap = new ToolStripMenuItem("Snap to grid", null, (_, _) => _app.SnapToGrid = !_app.SnapToGrid);
        _menu.Items.Add("Change note", null, (_, _) => ChangeNote());
        _menu.Items.Add(onTop);
        _menu.Items.Add(snap);
        _menu.Items.Add("Open in Google Keep", null, (_, _) => OpenExternal(Target));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add("Add another note", null, (_, _) => _app.AddWidget(this));
        _menu.Items.Add("Remove from desktop", null, (_, _) => Remove());
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(autostart);
        _menu.Items.Add("Quit", null, (_, _) => _app.Quit());
        _menu.Opening += (_, _) =>
        {
            onTop.Checked = State.OnTop;
            snap.Checked = _app.SnapToGrid;
            autostart.Checked = Autostart.Enabled;
        };
        Menus.MakeDark(_menu);
    }

    void ChangeNote(bool quietly = false)
    {
        _tucked = quietly;
        State.Note = State.Title = null;
        _app.Save();
        SendNote();
        UseBackground(DarkNote);
        ApplyLevel();
        if (!quietly) Activate();
    }

    /// <summary>Back down on the desktop, whatever had it in front, until the widgets are called forward again.</summary>
    void Minimize()
    {
        _tucked = true;
        _app.ReturnToApp();
    }

    public void CallForward() => _tucked = false;

    void Remove()
    {
        _app.Remove(this);
        Shutdown();
    }

    public void Shutdown()
    {
        _closing = true;
        Close();
    }

    // ---- Window ----

    /// <summary>
    /// Setting up happens in front of everything; a finished widget lives down on the desktop. During Show Desktop
    /// the desktop window itself is in the topmost band, so a widget has to go there too to stay on top of it.
    /// </summary>
    public void ApplyLevel()
    {
        if (!IsHandleCreated) return;
        bool front = Front;
        _zLocked = false;
        if (front) Native.Reorder(Handle, Native.HWND_TOPMOST);
        else Native.SendToDesktop(Handle);
        _zLocked = !front;
        _minimizeButton.Visible = OverApps; // down on the desktop there's nothing to minimize out of the way of
        Invalidate();
    }

    /// <summary>Puts the widget back if Windows moved things around it: the desktop over it, or an app under it.</summary>
    public void KeepLevel()
    {
        if (!IsHandleCreated) return;
        bool placed = Front ? Native.IsTopmost(Handle) : Native.IsOnDesktop(Handle);
        if (!placed) ApplyLevel();
    }

    // Edges land on a grid that starts at the corner of the screen's work area, so widgets line up and the gaps
    // between them come out even. Moving snaps the corner; resizing snaps whichever edges are being dragged.
    void SnapToGrid(IntPtr proposed, int sizingEdge)
    {
        var r = Marshal.PtrToStructure<Native.RECT>(proposed);
        var area = Screen.FromRectangle(Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)).WorkingArea;
        int cell = GridCell;
        int X(int x) => area.Left + (int)Math.Round((x - area.Left) / (double)cell) * cell;
        int Y(int y) => area.Top + (int)Math.Round((y - area.Top) / (double)cell) * cell;

        if (sizingEdge == 0)
        {
            int dx = X(r.Left) - r.Left, dy = Y(r.Top) - r.Top;
            r.Left += dx; r.Right += dx; r.Top += dy; r.Bottom += dy;
        }
        else
        {
            if (sizingEdge is Native.WMSZ_LEFT or Native.WMSZ_TOPLEFT or Native.WMSZ_BOTTOMLEFT)
                r.Left = Math.Min(X(r.Left), r.Right - MinimumSize.Width);
            if (sizingEdge is Native.WMSZ_RIGHT or Native.WMSZ_TOPRIGHT or Native.WMSZ_BOTTOMRIGHT)
                r.Right = Math.Max(X(r.Right), r.Left + MinimumSize.Width);
            if (sizingEdge is Native.WMSZ_TOP or Native.WMSZ_TOPLEFT or Native.WMSZ_TOPRIGHT)
                r.Top = Math.Min(Y(r.Top), r.Bottom - MinimumSize.Height);
            if (sizingEdge is Native.WMSZ_BOTTOM or Native.WMSZ_BOTTOMLEFT or Native.WMSZ_BOTTOMRIGHT)
                r.Bottom = Math.Max(Y(r.Bottom), r.Top + MinimumSize.Height);
        }
        Marshal.StructureToPtr(r, proposed, false);
    }

    void LayoutChrome()
    {
        int grip = Px(Grip), bar = Px(BarHeight), button = Px(ButtonSize);
        Padding = new Padding(grip, bar, grip, grip);
        MinimumSize = new Size(Px(220), Px(160));

        _titleFont = new Font("Segoe UI Semibold", Px(16), GraphicsUnit.Pixel);
        _menuButton.Font = _addButton.Font = _minimizeButton.Font = new Font("Segoe Fluent Icons", Px(14), GraphicsUnit.Pixel);
        _menuButton.ForeColor = _addButton.ForeColor = _minimizeButton.ForeColor = DimColor;
        _menuButton.Bounds = new Rectangle(ClientSize.Width - grip - button - Px(4), (bar - button) / 2 + Px(2), button, button);
        _addButton.Bounds = new Rectangle(_menuButton.Left - button, _menuButton.Top, button, button);
        _minimizeButton.Bounds = new Rectangle(_addButton.Left - button, _menuButton.Top, button, button);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        LayoutChrome();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        int left = Px(Grip + 16), right = _minimizeButton.Visible ? _minimizeButton.Left : _addButton.Left;
        var area = new Rectangle(left, Px(2), right - left, Px(BarHeight));
        TextRenderer.DrawText(e.Graphics, Heading, _titleFont, area, ForeColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }

    protected override bool ShowWithoutActivation => !NeedsAttention;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= Native.CS_DROPSHADOW;
            // No taskbar button and no Alt+Tab entry, done with the style alone. Hiding a form from the taskbar the
            // WinForms way gives it a hidden owner window, and Windows moves owned windows along with their owner,
            // which dragged widgets over apps and left them stranded under the desktop.
            cp.ExStyle = (cp.ExStyle | Native.WS_EX_TOOLWINDOW) & ~Native.WS_EX_APPWINDOW;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Native.RoundCorners(Handle);
        ApplyLevel();
        if (!_webStarted)
        {
            _webStarted = true;
            _ = StartWebAsync();
        }
    }

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case Native.WM_NCHITTEST:
                m.Result = HitTest(PointToClient(new Point((short)(long)m.LParam, (short)((long)m.LParam >> 16))));
                return;
            case Native.WM_NCRBUTTONUP:
                _menu.Show(Cursor.Position);
                return;
            case Native.WM_MOVING or Native.WM_SIZING when _app.SnapToGrid:
                SnapToGrid(m.LParam, m.Msg == Native.WM_SIZING ? (int)m.WParam : 0);
                break;
            case Native.WM_WINDOWPOSCHANGING when _zLocked:
                // Clicking a window raises it, and a desktop widget has to stay down with the wallpaper.
                var pos = Marshal.PtrToStructure<Native.WINDOWPOS>(m.LParam);
                pos.flags |= Native.SWP_NOZORDER;
                Marshal.StructureToPtr(pos, m.LParam, false);
                break;
        }
        base.WndProc(ref m);
    }

    int HitTest(Point p)
    {
        int grip = Px(Grip);
        bool left = p.X < grip, right = p.X >= ClientSize.Width - grip;
        bool top = p.Y < grip, bottom = p.Y >= ClientSize.Height - grip;
        if (top) return left ? Native.HTTOPLEFT : right ? Native.HTTOPRIGHT : Native.HTTOP;
        if (bottom) return left ? Native.HTBOTTOMLEFT : right ? Native.HTBOTTOMRIGHT : Native.HTBOTTOM;
        if (left) return Native.HTLEFT;
        if (right) return Native.HTRIGHT;
        return p.Y < Px(BarHeight) ? Native.HTCAPTION : Native.HTCLIENT;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        UseMemoryLevel();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        UseMemoryLevel();
    }

    protected override void OnResizeEnd(EventArgs e)
    {
        base.OnResizeEnd(e);
        State.Window = [Left, Top, Width, Height];
        _app.Save();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        // Alt+F4 while typing in a note shouldn't take the widget off the desktop.
        if (!_closing && e.CloseReason is CloseReason.UserClosing or CloseReason.None) e.Cancel = true;
        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _menu.Dispose();
            _titleFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
