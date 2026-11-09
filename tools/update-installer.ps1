# Makes a new KeepWidget-Setup.exe from the previous one by swapping the app inside it, with Windows' own resource API,
# so no compiler is needed. The setup stub, icon and uninstaller stay as they were. A full rebuild of the installer is
# Downloads\Misc\BlackoutTray\native\build.ps1, which needs zig.
#   update-installer.ps1 -Installer ...\KeepWidget-Setup.exe [-Payload dist\KeepWidget.exe] [-Expected installed.exe] -Out new.exe
# -Expected stops it unless the old installer holds exactly that exe, a check that it's the right installer.
param([Parameter(Mandatory)][string]$Installer, [string]$Payload = "$PSScriptRoot\..\dist\KeepWidget.exe",
      [string]$Expected, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public static class Res {
  [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern IntPtr BeginUpdateResourceW(string file, bool deleteExisting);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool UpdateResourceW(IntPtr h, IntPtr type, IntPtr name, ushort lang, byte[] data, uint size);
  [DllImport("kernel32.dll", SetLastError=true)] static extern bool EndUpdateResourceW(IntPtr h, bool discard);
  [DllImport("kernel32.dll", SetLastError=true, CharSet=CharSet.Unicode)] static extern IntPtr LoadLibraryExW(string file, IntPtr h, uint flags);
  [DllImport("kernel32.dll")] static extern bool FreeLibrary(IntPtr h);
  [DllImport("kernel32.dll")] static extern IntPtr FindResourceExW(IntPtr h, IntPtr type, IntPtr name, ushort lang);
  [DllImport("kernel32.dll")] static extern IntPtr LoadResource(IntPtr h, IntPtr res);
  [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr h);
  [DllImport("kernel32.dll")] static extern uint SizeofResource(IntPtr h, IntPtr res);
  public delegate bool LangProc(IntPtr h, IntPtr type, IntPtr name, ushort lang, IntPtr param);
  [DllImport("kernel32.dll")] static extern bool EnumResourceLanguagesW(IntPtr h, IntPtr type, IntPtr name, LangProc cb, IntPtr param);
  const uint AsImage = 0x2 | 0x20; // LOAD_LIBRARY_AS_DATAFILE | LOAD_LIBRARY_AS_IMAGE_RESOURCE
  static IntPtr Open(string file) {
    var m = LoadLibraryExW(file, IntPtr.Zero, AsImage);
    if (m == IntPtr.Zero) throw new Exception("can't map " + file + ": error " + Marshal.GetLastWin32Error());
    return m;
  }
  public static List<ushort> Langs(string file, int type, int id) {
    var list = new List<ushort>(); var m = Open(file);
    try { EnumResourceLanguagesW(m, (IntPtr)type, (IntPtr)id, (h, t, n, lang, p) => { list.Add(lang); return true; }, IntPtr.Zero); }
    finally { FreeLibrary(m); }
    return list;
  }
  public static byte[] Read(string file, int type, int id, ushort lang) {
    var m = Open(file);
    try {
      var r = FindResourceExW(m, (IntPtr)type, (IntPtr)id, lang);
      if (r == IntPtr.Zero) return null;
      var size = SizeofResource(m, r); var data = new byte[size];
      Marshal.Copy(LockResource(LoadResource(m, r)), data, 0, (int)size);
      return data;
    } finally { FreeLibrary(m); }
  }
  public static void Replace(string file, int type, int id, ushort lang, byte[] data) {
    var h = BeginUpdateResourceW(file, false);
    if (h == IntPtr.Zero) throw new Exception("BeginUpdateResource failed: " + Marshal.GetLastWin32Error());
    if (!UpdateResourceW(h, (IntPtr)type, (IntPtr)id, lang, data, (uint)data.Length)) {
      int e = Marshal.GetLastWin32Error(); EndUpdateResourceW(h, true); throw new Exception("UpdateResource failed: " + e); }
    if (!EndUpdateResourceW(h, false)) throw new Exception("EndUpdateResource failed: " + Marshal.GetLastWin32Error());
  }
}
'@
function Hash([byte[]]$b) { $sha = [Security.Cryptography.SHA256]::Create(); try { [BitConverter]::ToString($sha.ComputeHash($b)).Replace('-', '') } finally { $sha.Dispose() } }

# setup.c reads its files from RT_RCDATA resources numbered from 100; KeepWidget's installer has just the one.
# (PowerShell names ignore case, so these must not be called $Payload.)
$RT_RCDATA = 10; $FirstFile = 100
Copy-Item $Installer $Out -Force
$langs = [Res]::Langs($Out, $RT_RCDATA, $FirstFile)
if ($langs.Count -ne 1) { throw "expected one payload resource, found $($langs.Count)" }
if ([Res]::Read($Out, $RT_RCDATA, $FirstFile + 1, $langs[0])) { throw 'this installer carries more than one file; rebuild it with build.ps1' }
if ($Expected -and (Hash ([Res]::Read($Out, $RT_RCDATA, $FirstFile, $langs[0]))) -ne (Hash ([IO.File]::ReadAllBytes($Expected)))) {
    throw "$Installer doesn't hold $Expected"
}
$new = [IO.File]::ReadAllBytes((Resolve-Path $Payload))
[Res]::Replace($Out, $RT_RCDATA, $FirstFile, $langs[0], $new)
if ((Hash ([Res]::Read($Out, $RT_RCDATA, $FirstFile, $langs[0]))) -ne (Hash $new)) { throw 'the new payload did not read back' }
foreach ($t in 14, 24, 16) { if (([Res]::Langs($Out, $t, 1)).Count -eq 0) { throw "resource type $t went missing" } } # icon, manifest, version
"wrote $Out ({0:N0} bytes)" -f (Get-Item $Out).Length
