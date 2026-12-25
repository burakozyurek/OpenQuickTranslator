$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fx  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fx\WPF"

if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

# Clean legacy root build litter if present
$legacyExe = Join-Path $PSScriptRoot "QuickTranslateTR.exe"
if (Test-Path $legacyExe) {
    Remove-Item $legacyExe -Force -ErrorAction SilentlyContinue
}
$legacyTest = Join-Path $PSScriptRoot "selftest_output.txt"
if (Test-Path $legacyTest) {
    Remove-Item $legacyTest -Force -ErrorAction SilentlyContinue
}

$distDir = Join-Path $PSScriptRoot "dist"
if (-not (Test-Path $distDir)) {
    New-Item -ItemType Directory -Path $distDir | Out-Null
}

$iconPath  = Join-Path $distDir "app.ico"
$outExe    = Join-Path $distDir "QuickTranslateTR.exe"
$setupExe  = Join-Path $distDir "QuickTranslateTR-Setup.exe"

$commonRefs = @(
    "/r:$fx\System.dll",
    "/r:$fx\System.Core.dll",
    "/r:$fx\System.Drawing.dll",
    "/r:$fx\System.Windows.Forms.dll",
    "/r:$fx\System.Net.Http.dll",
    "/r:$fx\System.Web.Extensions.dll",
    "/r:$fx\System.Xaml.dll",
    "/r:$wpf\WindowsBase.dll",
    "/r:$wpf\PresentationCore.dll",
    "/r:$wpf\PresentationFramework.dll"
)

$appSources = @(
    (Join-Path $PSScriptRoot "src\AssemblyInfo.cs"),
    (Join-Path $PSScriptRoot "src\AppIconBuilder.cs"),
    (Join-Path $PSScriptRoot "src\SetupHelper.cs"),
    (Join-Path $PSScriptRoot "src\KeyboardHook.cs"),
    (Join-Path $PSScriptRoot "src\TranslationService.cs"),
    (Join-Path $PSScriptRoot "src\LlmSettings.cs"),
    (Join-Path $PSScriptRoot "src\LlmService.cs"),
    (Join-Path $PSScriptRoot "src\SettingsWindow.cs"),
    (Join-Path $PSScriptRoot "src\OverlayWindow.cs"),
    (Join-Path $PSScriptRoot "src\Program.cs")
)

Write-Host "1/3 Generating application icon..."
$bootstrapArgs = @("/nologo", "/target:winexe", "/optimize+", "/out:$outExe") + $commonRefs + $appSources
& $csc @bootstrapArgs
if ($LASTEXITCODE -ne 0) { throw "Bootstrap build failed with exit code $LASTEXITCODE" }

Start-Process -FilePath $outExe -ArgumentList "--export-icon", "`"$iconPath`"" -Wait
if (-not (Test-Path $iconPath)) { throw "Failed to generate app.ico" }

Write-Host "2/3 Building portable executable (dist\QuickTranslateTR.exe)..."
$appArgs = @("/nologo", "/target:winexe", "/optimize+", "/win32icon:$iconPath", "/out:$outExe") + $commonRefs + $appSources
& $csc @appArgs
if ($LASTEXITCODE -ne 0) { throw "App build failed with exit code $LASTEXITCODE" }

Write-Host "3/3 Building Windows installer (dist\QuickTranslateTR-Setup.exe)..."
$installerSources = @(
    (Join-Path $PSScriptRoot "src\AssemblyInfo.cs"),
    (Join-Path $PSScriptRoot "src\SetupHelper.cs"),
    (Join-Path $PSScriptRoot "src\LlmSettings.cs"),
    (Join-Path $PSScriptRoot "src\InstallerProgram.cs")
)
$installerArgs = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/win32icon:$iconPath",
    "/resource:$outExe,QuickTranslateTR.exe",
    "/out:$setupExe"
) + $commonRefs + $installerSources

& $csc @installerArgs
if ($LASTEXITCODE -ne 0) { throw "Installer build failed with exit code $LASTEXITCODE" }

Remove-Item $iconPath -Force -ErrorAction SilentlyContinue

Write-Host "Build succeeded:"
Write-Host "  Installer : $setupExe"
Write-Host "  Portable  : $outExe"
