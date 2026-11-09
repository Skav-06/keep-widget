# KeepWidget

Your Google Keep notes as widgets on the Windows desktop. It's a small native shell (C# / WinForms) around the
real Keep web app, rendered by the Edge WebView2 runtime that ships with Windows 11. Google's Keep API is only
for Workspace accounts, so hosting the real page is the way to get a personal account's notes, and it means
ticking, typing and syncing are all Keep's own.

## Install

`Downloads\Misc\Installers\KeepWidget-Setup.exe` installs to `%LOCALAPPDATA%\Programs\KeepWidget`, adds shortcuts and
the logon entry, and appears in Apps for uninstalling. Running it again over an installed copy closes that copy, swaps
the app and starts it again; settings and sign-in stay. It's made by `Downloads\Misc\BlackoutTray\native\build.ps1`
(needs zig), or for an update, `tools\update-installer.ps1` swaps a new `dist\KeepWidget.exe` into the previous
installer without a compiler.

## Run

`KeepWidget.exe`, sign in to Google once in the window that opens, then click the note you want on the desktop.
Sign-in, notes and positions persist in `%LOCALAPPDATA%\KeepWidget`.

## Use

- Drag a widget by its top bar. Resize it from any edge or corner. Both are remembered, and both snap to a 20 px grid
  that starts at the corner of the screen, so widgets line up and the gaps between them come out even.
- Tick, edit and add items right in the widget. Changes sync both ways, usually within a couple of seconds.
- **Ctrl+Alt+K** brings all widgets in front of your apps until you click back into an app. Press it again to send them back.
- A minimize button (`-`) appears on the top bar whenever a widget is in front of your apps: brought forward, set to
  Keep on top, or waiting for you to pick a note or sign in. It sends the widget back down to the desktop and returns
  the keyboard to your app. Ctrl+Alt+K calls it forward again, and a Keep on top widget then stays on top as before.
- The `+` button on the top bar adds another note, placed beside this one. Add as many as you like.
- Ctrl + mouse wheel zooms a widget's text.
- Widgets stay on the desktop: behind your apps, off the taskbar and Alt+Tab, and still there after **Win+D**.

## Menus

The `...` button or a right-click on the top bar:

| Option | What it does |
| --- | --- |
| Change note | Puts a different note in this widget. |
| Keep on top | This widget stays above your apps. |
| Snap to grid | On by default, for all widgets. Off places them freely. |
| Open in Google Keep | Opens the note in your browser, for reminders, colours, labels and sharing. |
| Add another note | A new widget for another note. |
| Remove from desktop | Takes the widget away. The note itself isn't touched. |
| Start with Windows | Off by default. |
| Quit | Exits. Widgets come back next launch. |

The tray icon (Windows may tuck it behind the `^` arrow) has Bring to front, Add a note, Start with Windows and Quit.
Left-click it to bring the widgets forward.

## How the desktop part works

- `WidgetForm` is a frameless tool window held directly above the desktop window, with z-order changes blocked in
  `WM_WINDOWPOSCHANGING` so clicking it doesn't raise it.
- It has no owner window. WinForms gives a form hidden from the taskbar a hidden owner, and Windows moves owned windows
  together with their owner, which dragged widgets over apps and left one stranded under the desktop after Show Desktop.
  The tool-window style alone keeps it off the taskbar and Alt+Tab.
- Once a second each widget checks it's still where it belongs (`Native.IsOnDesktop`, or topmost when it should be in
  front) and puts itself back, because some of what Windows moves around it comes with no event.
- Show Desktop lifts the desktop window into the topmost band, which hides anything beneath it. `WidgetApp` watches
  foreground and minimize events and `Native.IsDesktopLifted` checks that the desktop is up with no app in front of it.
  If so, widgets go topmost until an app comes back.
- The desktop window doesn't always return to the bottom afterwards. It can stay up just under the app that came back,
  with minimized windows beneath it, so `Native.SendToDesktop` always places widgets relative to it, not at the bottom.
  To recreate that state for testing, raise a window that never takes focus during Show Desktop. Taking focus makes
  Windows drop the desktop, and other processes can't move the desktop window themselves.

## If Keep changes

`src\keep.js` holds everything that depends on Keep's page: its generated class names, what's hidden, and how a note
is opened. If a Keep update leaves a widget showing the whole page, that's the file to update. Single-key Keep
shortcuts (`e` archive, `#` delete) are blocked there so a stray key on a widget can't act on a note.

## Working on it from a Claude session

The Claude desktop app is a packaged (MSIX) app, and anything started from its shell gets a private overlay of
`%LOCALAPPDATA%`, `%APPDATA%` and `HKCU`. Reads look normal from inside, but Windows can't see what's written there.
A copy of KeepWidget started that way keeps its data in Claude's package folder, and its Start with Windows entry
never runs at login, even though reading it back from the same shell shows it's set.

That overlay is containment, so don't route around it. The app should be started by you from the desktop shortcut,
and Start with Windows set from its own menu. Startup state can be checked read-only from inside, through WMI or the
`Microsoft-Windows-Shell-Core/Operational` log. Other folders, like this one, Desktop and Documents, aren't affected,
and `--quit` works from either side.

## Build

Needs the .NET 8 SDK.

```powershell
.\build.ps1          # -> dist\KeepWidget.exe
```

`KeepWidget.exe --quit` closes a running copy cleanly; the build does this itself.
Building with `-p:DefineConstants=TESTBUILD` makes a test copy with its own lock and its data in `%TEMP%\KeepWidgetTest`,
so it runs beside the real widgets without touching them.
`tools\make-icon.ps1` regenerates `src\app.ico`.
