param(
    [string]$InstallDir = "$env:LOCALAPPDATA\Programs\CrispDock"
)

$ErrorActionPreference = 'Stop'

$repo = 'silasnetwin/CrispDock'
$api = "https://api.github.com/repos/$repo/releases/latest"

Write-Host "CrispDock Installer" -ForegroundColor Cyan
Write-Host "Installationsordner: $InstallDir"

# Stop running instance
$proc = Get-Process CrispDock -ErrorAction SilentlyContinue
if ($proc) {
    Write-Host "Beende laufende CrispDock-Instanz..."
    $proc | Stop-Process -Force
    Start-Sleep -Seconds 1
}

New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null

$release = Invoke-RestMethod -Uri $api -Headers @{ 'User-Agent' = 'CrispDock-Installer' }
$asset = $release.assets | Where-Object { $_.name -eq 'CrispDock.exe' } | Select-Object -First 1
if (-not $asset) {
    throw "Keine CrispDock.exe im neuesten Release gefunden: $($release.tag_name)"
}

$target = Join-Path $InstallDir 'CrispDock.exe'
$tmp = Join-Path $env:TEMP 'CrispDock-download.exe'

Write-Host "Lade $($release.tag_name) herunter..."
Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $tmp -Headers @{ 'User-Agent' = 'CrispDock-Installer' }

Move-Item -Force -Path $tmp -Destination $target

Write-Host "Starte CrispDock..."
Start-Process -FilePath $target

Write-Host "Fertig! CrispDock $($release.tag_name) wurde installiert." -ForegroundColor Green
