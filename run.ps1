# Build (if needed) and run the SE3D launcher.
#
#   .\run.ps1
#   .\run.ps1 -Build                 always rebuild first
#   .\run.ps1 -Project .\projects\SampleScene

[CmdletBinding()]
param(
    [switch]$Build,
    [string]$Project = ''
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$exe = Join-Path $root 'bin\SE3D.exe'

if ($Build -or -not (Test-Path $exe)) {
    & (Join-Path $root 'build.ps1')
}

$args = @()
if ($Project) {
    $args += @('--project', (Resolve-Path $Project).Path)
}

Start-Process -FilePath $exe -ArgumentList $args
