$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $Csc)) {
    throw "csc.exe not found at $Csc"
}

$OutExe = Join-Path $Root "EyePlayer.exe"
$IconPath = Join-Path $Root "eyeplayer_apple.ico"
if (-not (Test-Path $IconPath)) {
    $IconPath = Join-Path $Root "frosteye.ico"
}
$LogoPath = Join-Path $Root "src\eyeplayer_logo.png"
$Sources = Get-ChildItem -Path (Join-Path $Root "src") -Filter "*.cs" | ForEach-Object { $_.FullName }

$ArgsList = @(
    "/nologo",
    "/target:winexe",
    "/platform:x64",
    "/optimize+",
    "/codepage:65001",
    "/utf8output",
    "/out:$OutExe",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Net.Http.dll",
    "/reference:System.Web.Extensions.dll",
    "/reference:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\PresentationCore.dll",
    "/reference:C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF\WindowsBase.dll",
    "/reference:System.Xaml.dll"
)
if (Test-Path $IconPath) {
    $ArgsList += "/win32icon:$IconPath"
}
if (Test-Path $LogoPath) {
    $ArgsList += "/resource:$LogoPath,FrostEyePlayer.eyeplayer_logo.png"
}
$HandLeftPath = Join-Path $Root "src\hand_left.png"
$HandRightPath = Join-Path $Root "src\hand_right.png"
if (Test-Path $HandLeftPath) {
    $ArgsList += "/resource:$HandLeftPath,FrostEyePlayer.hand_left.png"
}
if (Test-Path $HandRightPath) {
    $ArgsList += "/resource:$HandRightPath,FrostEyePlayer.hand_right.png"
}
$StormPath = Join-Path $Root "src\winter_storm.bin"
if (Test-Path $StormPath) {
    $ArgsList += "/resource:$StormPath,FrostEyePlayer.winter_storm.bin"
}

$WinRtRefs = @(
    "C:\Windows\System32\WinMetadata\Windows.Media.winmd",
    "C:\Windows\System32\WinMetadata\Windows.Foundation.winmd",
    "C:\Windows\System32\WinMetadata\Windows.Storage.winmd",
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.dll",
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.WindowsRuntime.dll",
    "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\System.Runtime.InteropServices.WindowsRuntime.dll"
)
$AllWinRtPresent = $true
foreach ($refPath in $WinRtRefs) {
    if (-not (Test-Path $refPath)) {
        $AllWinRtPresent = $false
        break
    }
}
if ($AllWinRtPresent) {
    $ArgsList += "/define:HAS_WINRT"
    foreach ($refPath in $WinRtRefs) {
        $ArgsList += "/reference:$refPath"
    }
}

$ArgsList += $Sources

Write-Host "Building EyePlayer.exe..."
& $Csc @ArgsList
if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}
Write-Host "Built successfully: $OutExe"
