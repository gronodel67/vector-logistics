[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Windows', 'Linux', 'MacOS', 'Android', 'IOS')][string[]]$Target,
    [Parameter(Mandatory)][ValidatePattern('^m6\.[A-Za-z0-9._-]{1,80}$')][string]$BuildId,
    [switch]$AndroidEmulator,
    [switch]$CleanAndroidBuild,
    [switch]$IosSimulator,
    [switch]$TailnetStaging,
    [switch]$Leaderboard,
    [string]$UltraSource,
    [string]$UnityEditor = $env:UNITY_EDITOR
)

$ErrorActionPreference = 'Stop'
if (!$UnityEditor) { throw 'Set UNITY_EDITOR to the pinned Unity 2022.3.62f3 executable.' }
if ($AndroidEmulator -and $Target -notcontains 'Android') { throw 'AndroidEmulator requires the Android target.' }
if ($CleanAndroidBuild -and $Target -notcontains 'Android') { throw 'CleanAndroidBuild requires the Android target.' }
if ($IosSimulator -and $Target -notcontains 'IOS') { throw 'IosSimulator requires the IOS target.' }
$editor = (Resolve-Path -LiteralPath $UnityEditor).Path
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$ultra = if ($UltraSource) { (Resolve-Path -LiteralPath $UltraSource).Path }
$engineTarget = @{Windows='Win64'; Linux='Linux64'; MacOS='OSXUniversal'; Android='Android'; IOS='iOS'}
$buildRoot = Join-Path $root "out/M6/platforms/$BuildId"
New-Item -ItemType Directory -Force -Path $buildRoot | Out-Null

foreach ($platform in $Target) {
    $folder = $platform.ToLowerInvariant()
    if ($platform -eq 'Android' -and $AndroidEmulator) { $folder = 'android-emulator' }
    if ($platform -eq 'IOS' -and $IosSimulator) { $folder = 'ios-simulator' }
    $output = Join-Path $buildRoot $folder
    $log = Join-Path $buildRoot "$folder.log"
    $arguments = @(
        '-batchmode', '-quit', '-nographics', '-projectPath', ('"' + $root + '"'),
        '-buildTarget', $engineTarget[$platform], '-executeMethod', "VectorLogistics.Editor.ReleaseBuildCli.$platform",
        '-logFile', ('"' + $log + '"'), "--m6-build-id=$BuildId", ('"--m6-build-output=' + $output + '"')
    )
    if ($platform -eq 'Android' -and $AndroidEmulator) { $arguments += '--m6-android-emulator' }
    if ($platform -eq 'Android' -and $CleanAndroidBuild) { $arguments += '--m6-clean-build' }
    if ($platform -eq 'IOS' -and $IosSimulator) { $arguments += '--m6-ios-simulator' }
    if ($TailnetStaging) { $arguments += '--m6-tailnet-staging' }
    if ($Leaderboard) { $arguments += '--m6-leaderboard' }
    if ($ultra) { $arguments += ('"--m6-ultra-source=' + $ultra + '"') }
    $run = Start-Process -FilePath $editor -ArgumentList $arguments -WindowStyle Hidden -PassThru
    $run.WaitForExit()
    if ($run.ExitCode -ne 0) { throw "$platform exited with code $($run.ExitCode). See $log" }
    $manifestPath = Join-Path $output 'player/BuildManifest.json'
    if (!(Test-Path -LiteralPath $manifestPath)) { throw "$platform did not produce $manifestPath" }
    $manifest = Get-Content -Raw -Encoding utf8 -LiteralPath $manifestPath | ConvertFrom-Json
    if ($manifest.buildId -ne $BuildId) { throw "$platform produced a different build ID" }
    Write-Output "$platform $BuildId $manifestPath"
}
