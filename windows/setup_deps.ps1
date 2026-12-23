$ErrorActionPreference = "Stop"
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
$BinDir = Join-Path $Root "bin"
if (-not (Test-Path $BinDir)) {
    New-Item -ItemType Directory -Path $BinDir | Out-Null
}

# 1. Download yt-dlp.exe
$YtDlpPath = Join-Path $BinDir "yt-dlp.exe"
if (-not (Test-Path $YtDlpPath)) {
    Write-Host "Downloading yt-dlp.exe..."
    $YtDlpUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe"
    Invoke-WebRequest -Uri $YtDlpUrl -OutFile $YtDlpPath -UseBasicParsing
    Write-Host "Downloaded yt-dlp.exe"
} else {
    Write-Host "yt-dlp.exe already present."
}

# 2. Download & extract mpv.exe from shinchiro/mpv-winbuild-cmake (x86_64)
$MpvPath = Join-Path $BinDir "mpv.exe"
if (-not (Test-Path $MpvPath)) {
    Write-Host "Fetching latest mpv-x86_64 release metadata..."
    $ReleaseApi = "https://api.github.com/repos/shinchiro/mpv-winbuild-cmake/releases/latest"
    $Release = Invoke-RestMethod -Uri $ReleaseApi -Headers @{ "User-Agent" = "FrostEyePlayer-Setup" }
    $Asset = $Release.assets | Where-Object { $_.name -match "^mpv-x86_64-[0-9].*\.7z$" -and $_.name -notmatch "v3" } | Select-Object -First 1
    if (-not $Asset) {
        $Asset = $Release.assets | Where-Object { $_.name -match "^mpv-x86_64-.*\.7z$" } | Select-Object -First 1
    }
    if (-not $Asset) {
        throw "Could not find mpv-x86_64 .7z asset in shinchiro/mpv-winbuild-cmake latest release."
    }

    $TempDir = Join-Path $env:TEMP "frosteye_mpv_dl"
    if (Test-Path $TempDir) { Remove-Item -Recurse -Force $TempDir }
    New-Item -ItemType Directory -Path $TempDir | Out-Null

    $ArchivePath = Join-Path $TempDir $Asset.name
    Write-Host "Downloading $($Asset.name)..."
    Invoke-WebRequest -Uri $Asset.browser_download_url -OutFile $ArchivePath -UseBasicParsing

    Write-Host "Extracting mpv.exe via Windows tar..."
    & tar -xf $ArchivePath -C $TempDir "mpv.exe"
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $TempDir "mpv.exe"))) {
        Write-Host "Fallback full extraction to locate mpv.exe..."
        & tar -xf $ArchivePath -C $TempDir
    }

    $ExtractedMpv = Get-ChildItem -Path $TempDir -Filter "mpv.exe" -Recurse | Select-Object -First 1
    if (-not $ExtractedMpv) {
        throw "mpv.exe not found inside archive."
    }
    Copy-Item -Path $ExtractedMpv.FullName -Destination $MpvPath -Force

    # Also copy any companion DLLs if present next to mpv.exe (usually standalone, but just in case)
    $MpvDir = Split-Path -Parent $ExtractedMpv.FullName
    Get-ChildItem -Path $MpvDir -Filter "*.dll" -ErrorAction SilentlyContinue | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $BinDir $_.Name) -Force
    }

    Remove-Item -Recurse -Force $TempDir
    Write-Host "Installed mpv.exe to $MpvPath"
} else {
    Write-Host "mpv.exe already present."
}
