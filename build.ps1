# Builds dist\KeepWidget.exe (single file, needs the .NET 8 Desktop Runtime + WebView2, both standard on Windows 11).
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

if (-not (Test-Path "$root\src\app.ico")) { & "$root\tools\make-icon.ps1" }

# A running copy holds the exe open, so ask it to quit and give it a moment to save.
$running = Get-Process KeepWidget -ErrorAction SilentlyContinue
if ($running) {
    & "$root\dist\KeepWidget.exe" --quit
    $running | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue
}
if (Test-Path "$root\dist") { Remove-Item "$root\dist\*" -Recurse -Force }

dotnet publish "$root\src\KeepWidget.csproj" -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none `
    -o "$root\dist"
exit $LASTEXITCODE
