# SE3D build script.
#
#   .\build.ps1                 build native (se3d.dll + SE3D.exe), editor, nc
#   .\build.ps1 -Target native  native only
#   .\build.ps1 -Target editor  editor only
#   .\build.ps1 -Target nc      nc compiler + samples only
#   .\build.ps1 -Configuration Release
#   .\build.ps1 -SkipNc         skip the script-language toolchain
#
# Requirements: Visual Studio 2022 (C++ workload), CMake, .NET 9 SDK.

[CmdletBinding()]
param(
    [ValidateSet('all', 'native', 'editor', 'nc')]
    [string]$Target = 'all',

    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',

    [switch]$Clean,

    [switch]$SkipNc
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$binDir = Join-Path $root 'bin'
$buildDir = Join-Path $root 'build'
$editorProj = Join-Path $root 'editor\SE3D.Editor\SE3D.Editor.csproj'
$ncProj = Join-Path $root 'nc\se3dnc.csproj'
$ncTests = Join-Path $root 'nc\Tests\se3dnc-tests.csproj'
$ncSamples = Join-Path $root 'nc\Samples\SampleScripts.csproj'

function Write-Step([string]$text) {
    Write-Host ""
    Write-Host "==> $text" -ForegroundColor Cyan
}

function Find-VsDevShell {
    $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path $vswhere)) {
        throw "vswhere.exe not found. Install Visual Studio 2022 with the C++ workload."
    }

    $root = & $vswhere -latest -products * `
        -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 `
        -property installationPath
    if (-not $root) {
        throw "Visual Studio with MSVC C++ tools not found."
    }

    $devShell = Join-Path $root 'Common7\Tools\Microsoft.VisualStudio.DevShell.dll'
    if (-not (Test-Path $devShell)) {
        throw "DevShell module not found at $devShell"
    }
    return $devShell
}

function Invoke-InVsShell([scriptblock]$script) {
    $devShell = Find-VsDevShell
    Import-Module $devShell
    Enter-VsDevShell -VsInstallPath (Split-Path (Split-Path (Split-Path $devShell))) `
        -SkipAutomaticLocation -DevCmdArguments '-arch=x64' | Out-Null
    & $script
}

if ($Clean) {
    Write-Step "Cleaning build output"
    if (Test-Path $buildDir) { Remove-Item -Recurse -Force $buildDir }
    $editorBin = Join-Path $root 'editor\SE3D.Editor\bin'
    $editorObj = Join-Path $root 'editor\SE3D.Editor\obj'
    if (Test-Path $editorBin) { Remove-Item -Recurse -Force $editorBin }
    if (Test-Path $editorObj) { Remove-Item -Recurse -Force $editorObj }
}

if (-not (Test-Path $binDir)) {
    New-Item -ItemType Directory -Path $binDir | Out-Null
}

if ($Target -in @('all', 'native')) {
    Write-Step "Building native core + launcher ($Configuration)"
    Invoke-InVsShell {
        cmake -S $root -B $buildDir -G "Visual Studio 17 2022" -A x64
        if ($LASTEXITCODE -ne 0) { throw "CMake configure failed" }

        cmake --build $buildDir --config $Configuration
        if ($LASTEXITCODE -ne 0) { throw "CMake build failed" }
    }
}

if ($Target -in @('all', 'editor')) {
    Write-Step "Building editor ($Configuration)"
    $dotnetConfig = $Configuration
    dotnet build $editorProj -c $dotnetConfig -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Editor build failed" }

    # Publish editor next to the launcher so SE3D.exe finds it.
    Write-Step "Publishing editor to bin\Editor"
    $publishDir = Join-Path $binDir 'Editor'
    dotnet publish $editorProj -c $dotnetConfig -o $publishDir -v minimal
    if ($LASTEXITCODE -ne 0) { throw "Editor publish failed" }

    # Make sure the native core sits next to the editor as well.
    $nativeDll = Join-Path $binDir 'se3d.dll'
    if (Test-Path $nativeDll) {
        Copy-Item $nativeDll $publishDir -Force
    }
}

# --- nc toolchain ------------------------------------------------------

if (-not $SkipNc -and $Target -in @('all', 'nc')) {
    Write-Step "Building nc compiler"
    dotnet build $ncProj -c $Configuration -v minimal
    if ($LASTEXITCODE -ne 0) { throw "nc compiler build failed" }

    Write-Step "Running nc tests"
    dotnet run --project $ncTests -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "nc tests failed" }

    Write-Step "Compiling example scripts"
    $ncDll = Join-Path $root "nc\bin\$Configuration\net9.0\se3dnc.dll"
    $examples = Join-Path $root 'examples'
    if (Test-Path $examples) {
        Get-ChildItem $examples -Filter *.nc | ForEach-Object {
            dotnet $ncDll build $_.FullName
            if ($LASTEXITCODE -ne 0) { throw "nc compile failed: $($_.Name)" }
        }
    }

    # Contract test: the generated C# must actually compile.
    Write-Step "Verifying generated C# compiles"
    dotnet build $ncSamples -c $Configuration -v minimal
    if ($LASTEXITCODE -ne 0) { throw "generated C# failed to compile" }

    # Script host: runtime compilation of nc scripts for Play mode.
    Write-Step "Building script host"
    $scriptHost = Join-Path $root 'scripts\SE3D.ScriptHost\SE3D.ScriptHost.csproj'
    dotnet build $scriptHost -c $Configuration -v minimal
    if ($LASTEXITCODE -ne 0) { throw "script host build failed" }

    Write-Step "Running script host smoke test"
    $smoke = Join-Path $root 'scripts\Smoke\SE3D.Smoke.csproj'
    dotnet run --project $smoke -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "script host smoke test failed" }

    Write-Step "Verifying visual editor output"
    $visual = Join-Path $root 'scripts\Visual\SE3D.VisualCheck.csproj'
    dotnet run --project $visual -c $Configuration
    if ($LASTEXITCODE -ne 0) { throw "visual editor output failed" }
    # Ship the compiler next to the editor binaries.
    $ncPublish = Join-Path $binDir 'nc'
    dotnet publish $ncProj -c $Configuration -o $ncPublish -v minimal
    if ($LASTEXITCODE -ne 0) { throw "nc publish failed" }

    # Game player: the runtime a packaged project runs on.
    Write-Step "Building game player"
    $playerProj = Join-Path $root 'player\SE3D.Player\SE3D.Player.csproj'
    dotnet build $playerProj -c $Configuration -v minimal
    if ($LASTEXITCODE -ne 0) { throw "game player build failed" }
}

Write-Host ""
Write-Host "Build finished." -ForegroundColor Green
if (Test-Path (Join-Path $binDir 'SE3D.exe')) {
    Write-Host "  Launcher: $(Join-Path $binDir 'SE3D.exe')"
}
if (Test-Path (Join-Path $binDir 'nc\se3dnc.exe')) {
    Write-Host "  nc compiler: $(Join-Path $binDir 'nc\se3dnc.exe')"
}
Write-Host ""
Write-Host "Run with: .\run.ps1"