$ErrorActionPreference = "Stop"
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$icoPath = Join-Path $dir "app.ico"
$avatarPath = Join-Path $dir "avatar.png"
$logoDarkPath = Join-Path $dir "logo_dark.png"
$logoLightPath = Join-Path $dir "logo_light.png"
$logoCutoutPath = Join-Path $dir "logo_cutout.png"
$sampleGamePath = Join-Path $dir "sample_game.jpg"
$outExe = Join-Path $dir "MD Filter.exe"

$fontReg = "$env:LOCALAPPDATA\Microsoft\Windows\Fonts\AlibabaPuHuiTi-3-55-Regular.ttf"
$fontSemi = "$env:LOCALAPPDATA\Microsoft\Windows\Fonts\AlibabaPuHuiTi-3-75-SemiBold.ttf"

# 1. Clean stale assets & regenerate fresh pea-pod app.ico, logo_dark.png & logo_light.png
Remove-Item -Path $icoPath, $logoDarkPath, $logoLightPath, (Join-Path $dir "logo.png"), (Join-Path $dir "MD Game Filter Studio.exe"), (Join-Path $dir "毛豆滤镜小助手.exe") -Force -ErrorAction SilentlyContinue
& powershell -ExecutionPolicy Bypass -File (Join-Path $dir "GenerateAssets.ps1")

# 2. Compile standalone native x64 WinForms executable with embedded icon, dual logos & Alibaba PuHuiTi 3.0 fonts
$resArgs = @(
    "/resource:$icoPath,GameFilterStudio.app.ico",
    "/resource:$avatarPath,GameFilterStudio.avatar.png",
    "/resource:$logoDarkPath,GameFilterStudio.logo_dark.png",
    "/resource:$logoLightPath,GameFilterStudio.logo_light.png",
    "/resource:$logoCutoutPath,GameFilterStudio.logo_cutout.png",
    "/resource:$sampleGamePath,GameFilterStudio.sample_game.jpg"
)
if (Test-Path $fontReg) { $resArgs += "/resource:$fontReg,GameFilterStudio.AlibabaPuHuiTi-Regular.ttf" }
if (Test-Path $fontSemi) { $resArgs += "/resource:$fontSemi,GameFilterStudio.AlibabaPuHuiTi-SemiBold.ttf" }

& $csc `
    /nologo `
    /target:winexe `
    /platform:x64 `
    /optimize+ `
    /win32icon:$icoPath `
    @resArgs `
    /out:$outExe `
    /reference:System.dll `
    /reference:System.Drawing.dll `
    /reference:System.Windows.Forms.dll `
    (Join-Path $dir "AssemblyInfo.cs") `
    (Join-Path $dir "FilterPreset.cs") `
    (Join-Path $dir "FilterEngine.cs") `
    (Join-Path $dir "LiquidControls.cs") `
    (Join-Path $dir "DarkSlider.cs") `
    (Join-Path $dir "FilterPreviewPanel.cs") `
    (Join-Path $dir "UpdateManager.cs") `
    (Join-Path $dir "OverlayWindows.cs") `
    (Join-Path $dir "MainForm.cs") `
    (Join-Path $dir "Program.cs")

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

# 3. Install EXE into clean LocalAppData folder & place clean "MD Filter" shortcut on Desktop (hides .exe suffix!)
$installDir = Join-Path $env:LOCALAPPDATA "MDFilter"
New-Item -ItemType Directory -Force -Path $installDir | Out-Null
$installedExe = Join-Path $installDir "MD Filter.exe"
Copy-Item -Path $outExe -Destination $installedExe -Force

$desktopDir = [Environment]::GetFolderPath("Desktop")
Remove-Item -Path (Join-Path $desktopDir "MD Game Filter Studio.exe"), (Join-Path $desktopDir "毛豆滤镜小助手.exe"), (Join-Path $desktopDir "MD Filter.exe") -Force -ErrorAction SilentlyContinue

$shortcutPath = Join-Path $desktopDir "MD Filter.lnk"
$ws = New-Object -ComObject WScript.Shell
$sc = $ws.CreateShortcut($shortcutPath)
$sc.TargetPath = $installedExe
$sc.WorkingDirectory = $installDir
$sc.IconLocation = "$installedExe,0"
$sc.Description = "MD Filter - 毛豆滤镜小助手"
$sc.Save()

# 4. Notify Windows Shell to refresh desktop icon cache immediately
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public class ShellIconRefresh {
    [DllImport("shell32.dll")]
    public static extern void SHChangeNotify(int eventId, int flags, IntPtr item1, IntPtr item2);
}
"@ -ErrorAction SilentlyContinue
[ShellIconRefresh]::SHChangeNotify(0x08000000, 0x0000, [IntPtr]::Zero, [IntPtr]::Zero)

Write-Host "Build succeeded: $outExe" -ForegroundColor Green
Write-Host "Installed to: $installedExe" -ForegroundColor Cyan
Write-Host "Desktop shortcut created: $shortcutPath" -ForegroundColor Cyan
