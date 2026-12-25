param(
    [switch]$Silent,
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"

$setupExe = Join-Path $PSScriptRoot "dist\QuickTranslateTR-Setup.exe"

if (-not (Test-Path $setupExe)) {
    & (Join-Path $PSScriptRoot "build.ps1")
}

if ($Uninstall) {
    if ($Silent) {
        Start-Process -FilePath $setupExe -ArgumentList "--uninstall-silent" -Wait
    } else {
        Start-Process -FilePath $setupExe -ArgumentList "--uninstall" -Wait
    }
    exit 0
}

if ($Silent) {
    Start-Process -FilePath $setupExe -ArgumentList "--silent" -Wait
    Write-Host "QuickTranslate TR installed silently to $env:LOCALAPPDATA\Programs\QuickTranslateTR"
} else {
    Start-Process -FilePath $setupExe
}
