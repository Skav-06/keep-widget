namespace KeepWidget;

static class Program
{
#if TESTBUILD
    const string MutexName = "KeepWidgetTest.SingleInstance";
    const string ShowEventName = "KeepWidgetTest.Show";
    const string QuitEventName = "KeepWidgetTest.Quit";
#else
    const string MutexName = "KeepWidget.SingleInstance";
    const string ShowEventName = "KeepWidget.Show";
    const string QuitEventName = "KeepWidget.Quit";
#endif

    [STAThread]
    static void Main(string[] args)
    {
        // A second launch just pokes the running copy; --quit asks it to exit cleanly.
        using var mutex = new Mutex(false, MutexName);
        bool owned;
        try { owned = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { owned = true; }

        bool quit = args.Contains("--quit");
        if (!owned)
        {
            Native.AllowSetForegroundWindow(-1); // or the running copy can't take focus, and so can't tell when the user leaves
            try { using var ev = EventWaitHandle.OpenExisting(quit ? QuitEventName : ShowEventName); ev.Set(); } catch { }
            return;
        }
        if (quit) return;

        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        using var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, QuitEventName);
        ApplicationConfiguration.Initialize();

        using var app = new WidgetApp(Settings.Load());
        new Thread(() =>
        {
            var events = new WaitHandle[] { showEvent, quitEvent };
            while (true)
            {
                int signalled = WaitHandle.WaitAny(events);
                app.Post(signalled == 0 ? app.BringForward : app.Quit);
            }
        }) { IsBackground = true }.Start();

        Application.Run(app);
        mutex.ReleaseMutex();
    }
}
