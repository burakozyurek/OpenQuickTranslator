$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$fx  = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fx\WPF"

if (-not (Test-Path $csc)) {
    throw "C# compiler not found at $csc"
}

$outExe = Join-Path $PSScriptRoot "QuickTranslateTR.exe"
$sources = @(
    (Join-Path $PSScriptRoot "src\KeyboardHook.cs"),
    (Join-Path $PSScriptRoot "src\TranslationService.cs"),
    (Join-Path $PSScriptRoot "src\LlmSettings.cs"),
    (Join-Path $PSScriptRoot "src\LlmService.cs"),
    (Join-Path $PSScriptRoot "src\SettingsWindow.cs"),
    (Join-Path $PSScriptRoot "src\OverlayWindow.cs"),
    (Join-Path $PSScriptRoot "src\Program.cs")
)

$argsList = @(
    "/nologo",
    "/target:winexe",
    "/optimize+",
    "/out:$outExe",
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
) + $sources

Write-Host "Building QuickTranslateTR.exe..."
& $csc @argsList

if ($LASTEXITCODE -ne 0) {
    throw "Build failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $outExe"
