# Packages a SE3D project into a standalone game folder.
#
#   .\tools\pack.ps1 -Project .\projects\SampleScene -Output .\dist\MyGame
#
# The result contains SE3D.Player.exe, the native engine and the project files.
# Double clicking the exe starts the game without the editor.

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$Project,

    [string]$Output = '',

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Release',

    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$playerProj = Join-Path $root 'player\SE3D.Player\SE3D.Player.csproj'

if (-not (Test-Path $Project)) {
    throw "Project not found: $Project"
}

$Project = (Resolve-Path $Project).Path
$projectName = Split-Path $Project -Leaf

if (-not $Output) {
    $Output = Join-Path $root "dist\$projectName"
}

function Write-Step([string]$text) {
    Write-Host ""
    Write-Host "==> $text" -ForegroundColor Cyan
}

if (-not $NoBuild) {
    Write-Step "Publishing game player"
    dotnet publish $playerProj -c $Configuration -o $Output -v minimal
    if ($LASTEXITCODE -ne 0) { throw "player publish failed" }
}

Write-Step "Copying the native engine"
$engineDll = Join-Path $root "bin\se3d.dll"
if (-not (Test-Path $engineDll)) {
    throw "se3d.dll not found. Run .\build.ps1 first."
}
Copy-Item $engineDll $Output -Force

Write-Step "Copying the project"
$gameData = Join-Path $Output 'game'
if (Test-Path $gameData) { Remove-Item -Recurse -Force $gameData }
New-Item -ItemType Directory -Force -Path $gameData | Out-Null

Copy-Item (Join-Path $Project '*') $gameData -Recurse -Force

# The player looks for game.json next to the exe, so write a small manifest
# that points at the project entry scene.
Write-Step "Writing the game manifest"
$manifest = Get-Content (Join-Path $Project 'project.json') -Raw | ConvertFrom-Json
$entry = $manifest.entryScene

$gameManifest = [ordered]@{
    name       = $projectName
    si3dVersion = 'SE3D.01lc2e4'
    entryScene = "game/$entry"
}
$gameManifest | ConvertTo-Json | Set-Content (Join-Path $Output 'game.json') -Encoding UTF8

Write-Host ""
Write-Host "Packaged: $Output" -ForegroundColor Green
Write-Host "  Run: $(Join-Path $Output 'SE3D.Player.exe')"
