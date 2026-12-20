# Runs every automated check for Long Orbit and prints one summary.
# Works with the screen off or the PC locked: the game's scripted runs fall back to drawing the
# HUD through a texture when Windows reports no display.
#
#   .\verify.ps1                 rules tests, Unity build, then the scripted runs
#   .\verify.ps1 -SkipBuild      reuse the existing build
#   .\verify.ps1 -NoSetup        build from the committed scene and assets (what a release does)
#   .\verify.ps1 -RegenerateIcons  re-render the app icon PNGs during Setup (otherwise only when missing)
param(
    [switch]$SkipBuild,
    [switch]$NoSetup,
    [switch]$RegenerateIcons
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.7.0f1\Editor\Unity.exe'
$exe = Join-Path $root 'Build\Windows\LongOrbit.exe'
$logs = Join-Path $root 'Logs'
$failed = @()
New-Item -ItemType Directory -Force $logs | Out-Null

function Invoke-Player([string[]]$PlayerArgs) {
    $window = @('-screen-width', '540', '-screen-height', '960', '-screen-fullscreen', '0')
    $process = Start-Process -FilePath $exe -ArgumentList ($PlayerArgs + $window) -Wait -PassThru
    return $process.ExitCode
}

function Show-Result([string]$File) {
    if (-not (Test-Path $File)) { Write-Host "   no result file: $File"; return }
    $result = Get-Content $File -Raw | ConvertFrom-Json
    $passes = @($result.checks | Where-Object { $_ -like 'PASS*' }).Count
    Write-Host ("   {0}: passed={1}, checks {2}/{3}, logged errors {4}, fallback={5}, {6}" -f $result.phase, $result.passed, $passes, $result.checks.Count, $result.loggedErrors, $result.noDisplayFallback, $result.summary)
    # The staged startup behind the loading screen: time per step, and from launch to the HUD.
    if ($null -ne $result.startupMs) { Write-Host ("   startup: {0} (ready {1} ms after launch)" -f $result.startupSteps, $result.startupWallMs) }
    $result.checks | Where-Object { $_ -like 'FAIL*' } | ForEach-Object { Write-Host "   $_" }
    $result.errors | ForEach-Object { Write-Host "   $_" }
}

Write-Host '== Rules tests'
dotnet test (Join-Path $root 'Tests\LongOrbit.Core.Tests') --nologo -v q | Select-Object -Last 3
if ($LASTEXITCODE -ne 0) { $failed += 'rules tests' }

if (-not $SkipBuild) {
    Write-Host '== Unity build (a few minutes)'
    $method = if ($NoSetup) { 'LongOrbit.EditorTools.LongOrbitBuild.ReleaseWindows' } else { 'LongOrbit.EditorTools.LongOrbitBuild.SetupAndBuildWindows' }
    $buildArgs = @('-batchmode', '-quit', '-projectPath', "`"$root\Client.Unity`"", '-buildTarget', 'StandaloneWindows64', '-executeMethod', $method, '-logFile', "`"$logs\build.log`"")
    if ($RegenerateIcons -and -not $NoSetup) { $buildArgs += '-regenerate-icons' }
    $build = Start-Process -FilePath $unity -ArgumentList $buildArgs -Wait -PassThru
    if ($build.ExitCode -ne 0) {
        $failed += 'unity build'
        Select-String -Path "$logs\build.log" -Pattern 'error CS|Shader error|\[LongOrbit\]' | Select-Object -First 15 | ForEach-Object { Write-Host "   $($_.Line)" }
    } else { Write-Host '   build ok' }
}

if (Test-Path $exe) {
    $smoke = Join-Path $logs 'smoke'
    $save = Join-Path $logs 'smoke-save'
    foreach ($dir in @($smoke, $save)) {
        if (Test-Path $dir) { Remove-Item -Recurse -Force $dir }
        New-Item -ItemType Directory -Force $dir | Out-Null
    }

    Write-Host '== Scripted run: whole loop'
    if ((Invoke-Player @('-smoke', "`"$smoke`"", '-logFile', "`"$smoke\player.log`"")) -ne 0) { $failed += 'full loop run' }
    Show-Result (Join-Path $smoke 'smoke_result.json')

    Write-Host '== Scripted run: play, save and quit'
    if ((Invoke-Player @('-smoke-save', "`"$save`"", '-logFile', "`"$save\player_save.log`"")) -ne 0) { $failed += 'save run' }
    Show-Result (Join-Path $save 'result_save.json')
    $saveFile = Join-Path $save 'longorbit_save_v1.json'
    if (-not (Test-Path $saveFile)) { $failed += 'save file missing after quit' }

    Write-Host '== Scripted run: relaunch two hours later'
    if ((Invoke-Player @('-smoke-load', "`"$save`"", '-clockoffset', '7200000', '-logFile', "`"$save\player_load.log`"")) -ne 0) { $failed += 'load run' }
    Show-Result (Join-Path $save 'result_load.json')

    Write-Host '== Scripted run: newest save corrupted'
    if (Test-Path "$saveFile.bak") {
        Set-Content -Path $saveFile -Value '{ this is not a save file' -NoNewline
        if ((Invoke-Player @('-smoke-recover', "`"$save`"", '-clockoffset', '7200000', '-logFile', "`"$save\player_recover.log`"")) -ne 0) { $failed += 'recover run' }
        Show-Result (Join-Path $save 'result_recover.json')
    } else {
        Write-Host '   no backup save was written'
        $failed += 'backup save missing'
    }
} else {
    $failed += 'no built player'
}

Write-Host ''
if ($failed.Count -eq 0) { Write-Host 'ALL CHECKS PASSED'; exit 0 }
Write-Host ('FAILED: ' + ($failed -join ', '))
exit 1
