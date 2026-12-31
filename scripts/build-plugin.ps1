param(
    [string]$GameDir = $env:DOTABYSS_GAME_DIR,
    [string]$Dotnet = "dotnet"
)

$ErrorActionPreference = "Stop"
if ([string]::IsNullOrWhiteSpace($GameDir)) {
    throw "Pass -GameDir or set DOTABYSS_GAME_DIR."
}

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\AbyssSL\AbyssSL.csproj"
& $Dotnet build $project -c Release --nologo "-p:GameDir=$GameDir"
if ($LASTEXITCODE -ne 0) { throw "Plugin build failed." }

$out = Join-Path $root "dist\AbyssSL"
New-Item -ItemType Directory -Path $out -Force | Out-Null
Copy-Item (Join-Path $root "src\AbyssSL\bin\Release\AbyssSL.dll") (Join-Path $out "AbyssSL.dll") -Force
Copy-Item (Join-Path $root "runtime\*") $out -Recurse -Force
if (-not (Test-Path (Join-Path $out "config.json"))) {
    Copy-Item (Join-Path $root "config.example.json") (Join-Path $out "config.json") -Force
}
Write-Host "Plugin output: $out"
