<#
.SYNOPSIS
    Builds Dice Chess from source and launches it.

.DESCRIPTION
    Always builds first, so what runs is what is in the working tree. Anything after the named
    parameters goes to the game after Godot's `--` separator (see DevOptions.cs):
    --mode bot|bot-black|hotseat|botvbot, --level Easy|Medium|Hard, --seed <n>, --speed <x>,
    --bot-speed <x>, --replay <file>, --showcase. `.\run.cmd -- --help` lists them all.

.PARAMETER Capture
    Save one frame to this path and exit. Combine with -CaptureAfter for anything that moves.

.PARAMETER Godot
    Path to the Godot 4.8 .NET console executable. Defaults to $env:DICECHESS_GODOT, then the
    newest console build found under C:\prj\GodotSdk.

.EXAMPLE
    .\run.cmd
    Build and open the menu.

.EXAMPLE
    .\run.cmd -Capture out\botvbot.png -CaptureAfter 8 --mode botvbot --seed 3
    Watch eight seconds of bot-vs-bot and save the frame.
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch] $Headless,
    [switch] $NoBuild,
    [string] $Resolution = '1600x900',
    [string] $Capture,
    [double] $CaptureAfter = 0,
    [string] $Godot,
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $GameArguments
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot

function Resolve-GodotPath {
    param([string] $Explicit)

    foreach ($candidate in @($Explicit, $env:DICECHESS_GODOT)) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) {
            return (Resolve-Path -LiteralPath $candidate).Path
        }
    }

    # The console build writes GD.Print and engine errors to this terminal. Only 4.8 builds:
    # the project needs Godot.NET.Sdk 4.8 and .NET 11.
    $found = Get-ChildItem -Path 'C:\prj\GodotSdk' -Recurse -Filter 'Godot_v4.8*_mono_win64_console.exe' -ErrorAction SilentlyContinue |
        Sort-Object -Property Name -Descending |
        Select-Object -First 1

    if (-not $found) {
        throw 'No Godot 4.8 .NET executable found. Pass -Godot <path> or set $env:DICECHESS_GODOT.'
    }

    return $found.FullName
}

# -NoBuild: several copies at once (LAN tests) must not build over each other.
if (-not $NoBuild) {
    Write-Host 'Building...' -ForegroundColor DarkGray
    & dotnet build (Join-Path $root 'DiceChess.slnx') --nologo --verbosity quiet

    if ($LASTEXITCODE -ne 0) {
        Write-Host 'Build failed. Not launching.' -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

$godotPath = Resolve-GodotPath -Explicit $Godot

# First launch on a fresh clone: import resources once so the main scene exists.
if (-not (Test-Path -LiteralPath (Join-Path $root '.godot\uid_cache.bin'))) {
    Write-Host 'Importing project (first run)...' -ForegroundColor DarkGray
    & $godotPath --path $root --headless --import | Out-Null
}

$engineArguments = @('--path', $root, '--resolution', $Resolution)

if ($Headless) {
    $engineArguments += @('--headless', '--quit-after', '120')
}

$forGame = @()

if ($Capture) {
    $capturePath = [IO.Path]::GetFullPath($Capture, (Get-Location).Path)
    $captureDirectory = Split-Path -Parent $capturePath

    if ($captureDirectory -and -not (Test-Path -LiteralPath $captureDirectory)) {
        New-Item -ItemType Directory -Path $captureDirectory -Force | Out-Null
    }

    $forGame += @('--capture', $capturePath, '--capture-after', [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0}', $CaptureAfter))
}

if ($GameArguments) {
    $forGame += $GameArguments
}

if ($forGame) {
    $engineArguments += '--'
    $engineArguments += $forGame
}

Write-Host "Launching $(Split-Path -Leaf $godotPath)" -ForegroundColor DarkGray
& $godotPath @engineArguments
exit $LASTEXITCODE
