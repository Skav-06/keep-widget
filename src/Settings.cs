using System.Text.Json;
using Microsoft.Win32;

namespace KeepWidget;

sealed class WidgetState
{
    public string? Note { get; set; }    // path and fragment, "/u/0/#LIST/abc"; null until a note is picked
    public string? Title { get; set; }
    public int[]? Window { get; set; }   // x, y, width, height
    public double Zoom { get; set; } = 1.0;
    public bool OnTop { get; set; }
}

sealed class Settings
{
#if TESTBUILD
    public static readonly string DataDir = Path.Combine(Path.GetTempPath(), "KeepWidgetTest");
#else
    public static readonly string DataDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KeepWidget");
#endif
    static string FilePath => Path.Combine(DataDir, "settings.json");

    public List<WidgetState> Widgets { get; set; } = new();
    public bool SnapToGrid { get; set; } = true;

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataDir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { }
    }
}

static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "KeepWidget";

    public static bool Enabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(Name) is string;
        }
        set
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(Name, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(Name, false);
        }
    }
}
