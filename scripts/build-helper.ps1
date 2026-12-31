param(
    [string]$OutDir,
    [string]$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    [string]$WpfDir = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\WPF"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutDir)) {
    $OutDir = Join-Path $root "dist\AbyssSL"
}
New-Item -ItemType Directory -Path $OutDir -Force | Out-Null

$sources = @(
    (Join-Path $root "src\NinaPet\NinaPet.cs"),
    (Join-Path $root "src\NinaPet\SlSettingsWindow.cs"),
    (Join-Path $root "src\NinaPet\DropStatsWindow.cs"),
    (Join-Path $root "src\NinaPet\HotkeyUtil.cs")
)

$outExe = Join-Path $OutDir "NinaPet.exe"

& $Csc /nologo /target:winexe /platform:anycpu "/out:$outExe" `
    /lib:$WpfDir `
    /r:System.dll /r:System.Core.dll /r:WindowsBase.dll `
    /r:PresentationCore.dll /r:PresentationFramework.dll `
    /r:System.Xaml.dll /r:System.Web.Extensions.dll `
    $sources
if ($LASTEXITCODE -ne 0) { throw "Helper build failed." }
Write-Host "Helper output: $(Join-Path $OutDir 'NinaPet.exe')"
