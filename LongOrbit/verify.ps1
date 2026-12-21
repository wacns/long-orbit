# Runs every automated check for Long Orbit and prints one summary.
# Works with the screen off or the PC locked: the game's scripted runs fall back to drawing the
# HUD through a texture when Windows reports no display.
#
#   .\verify.ps1                 rules tests, Unity build, then the scripted runs
#   .\verify.ps1 -SkipBuild      reuse the existing build
#   .\verify.ps1 -NoSetup        build from the committed scene and assets (what a release does)
#   .\verify.ps1 -RegenerateIcons  re-render the app icon PNGs during Setup (otherwise only when missing)
#   .\verify.ps1 -SkipNoArt     skip the second whole-loop run without the art (-noart)
param(
    [switch]$SkipBuild,
    [switch]$NoSetup,
    [switch]$RegenerateIcons,
    [switch]$SkipNoArt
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

# The shipped third-party art (v0.27.0): every file and folder under Assets/LongOrbit/Art (but the
# ignored Source~ downloads) has a committed .meta, every shipped texture and font has a credits.json
# entry with a CC0 or OFL-1.1 licence, and both OFL texts ship. Returns the problems found.
# tools/check_art.py is the same check for the Release workflow: change both together.
function Test-Art {
    $issues = @()
    $artRoot = Join-Path $root 'Client.Unity\Assets\LongOrbit\Art'
    $shipped = Join-Path $artRoot 'Resources\LongOrbitArt'
    if (-not (Test-Path $shipped)) { return @("missing $shipped") }
    $tracked = @{}
    git -C $root ls-files -- 'Client.Unity/Assets/LongOrbit/Art' 'Client.Unity/Assets/LongOrbit/Art.meta' | ForEach-Object { $tracked[$_] = $true }
    $items = @(Get-Item $artRoot) + @(Get-ChildItem -Path $artRoot -Recurse -Force | Where-Object { $_.FullName -notmatch 'Source~' })
    foreach ($item in $items) {
        if ($item.Name -like '*.meta') { continue }
        $rel = $item.FullName.Substring($root.Length + 1).Replace('\', '/')
        if (-not $tracked.ContainsKey("$rel.meta")) { $issues += "no committed .meta for $rel" }
        if (-not $item.PSIsContainer -and -not $tracked.ContainsKey($rel)) { $issues += "not committed: $rel" }
    }
    $creditsFile = Join-Path $shipped 'credits.json'
    if (-not (Test-Path $creditsFile)) { return $issues + 'credits.json is missing' }
    $licences = @{}
    foreach ($entry in (Get-Content $creditsFile -Raw | ConvertFrom-Json).entries) {
        $licences[$entry.file] = $entry.licence
        if ($entry.licence -notin @('CC0', 'OFL-1.1')) { $issues += "credits.json: $($entry.file) has licence '$($entry.licence)' (only CC0 or OFL-1.1 may ship)" }
        if ($entry.licenceText -and -not (Test-Path (Join-Path $artRoot ('Resources\' + $entry.licenceText.Replace('/', '\') + '.txt')))) {
            $issues += "credits.json: the licence text $($entry.licenceText) of $($entry.file) is missing"
        }
    }
    Get-ChildItem -Path $shipped -Recurse -File -Include '*.png', '*.jpg', '*.tga', '*.exr', '*.ttf', '*.otf' | ForEach-Object {
        $rel = $_.FullName.Substring($shipped.Length + 1).Replace('\', '/')
        if (-not $licences.ContainsKey($rel)) { $issues += "no credits.json entry for shipped file $rel" }
    }
    foreach ($ofl in @('OFL-ChakraPetch.txt', 'OFL-NotoSans.txt')) {
        if (-not (Test-Path (Join-Path $shipped "Licences\$ofl"))) { $issues += "missing licence text Licences/$ofl" }
    }
    return $issues
}

function Show-Result([string]$File) {
    if (-not (Test-Path $File)) { Write-Host "   no result file: $File"; return }
    $result = Get-Content $File -Raw | ConvertFrom-Json
    $passes = @($result.checks | Where-Object { $_ -like 'PASS*' }).Count
    Write-Host ("   {0}: passed={1}, checks {2}/{3}, logged errors {4}, fallback={5}, {6}" -f $result.phase, $result.passed, $passes, $result.checks.Count, $result.loggedErrors, $result.noDisplayFallback, $result.summary)
    # The staged startup behind the loading screen: time per step, and from launch to the HUD.
    if ($null -ne $result.startupMs) { Write-Host ("   startup: {0} (ready {1} ms after launch)" -f $result.startupSteps, $result.startupWallMs) }
    if ($null -ne $result.art) { Write-Host "   art: $($result.art)" }
    $result.checks | Where-Object { $_ -like 'FAIL*' } | ForEach-Object { Write-Host "   $_" }
    $result.errors | ForEach-Object { Write-Host "   $_" }
}

Write-Host '== Rules tests'
dotnet test (Join-Path $root 'Tests\LongOrbit.Core.Tests') --nologo -v q | Select-Object -Last 3
if ($LASTEXITCODE -ne 0) { $failed += 'rules tests' }

Write-Host '== Art: licences and .meta files'
$artIssues = @(Test-Art)
if ($artIssues.Count -gt 0) {
    $failed += 'art licences or metas'
    $artIssues | Select-Object -First 20 | ForEach-Object { Write-Host "   $_" }
} else { Write-Host '   every art file has a committed .meta; every shipped texture and font is credited as CC0 or OFL-1.1' }

if (-not $SkipBuild) {
    # A release build (-NoSetup) must leave the tree as it found it: every .meta committed, nothing re-imported into git.
    $statusBefore = @(git -C $root status --porcelain --untracked-files=all -- .)
    Write-Host '== Unity build (a few minutes)'
    $method = if ($NoSetup) { 'LongOrbit.EditorTools.LongOrbitBuild.ReleaseWindows' } else { 'LongOrbit.EditorTools.LongOrbitBuild.SetupAndBuildWindows' }
    $buildArgs = @('-batchmode', '-quit', '-projectPath', "`"$root\Client.Unity`"", '-buildTarget', 'StandaloneWindows64', '-executeMethod', $method, '-logFile', "`"$logs\build.log`"")
    if ($RegenerateIcons -and -not $NoSetup) { $buildArgs += '-regenerate-icons' }
    $build = Start-Process -FilePath $unity -ArgumentList $buildArgs -Wait -PassThru
    if ($build.ExitCode -ne 0) {
        $failed += 'unity build'
        Select-String -Path "$logs\build.log" -Pattern 'error CS|Shader error|\[LongOrbit\]' | Select-Object -First 15 | ForEach-Object { Write-Host "   $($_.Line)" }
    } else { Write-Host '   build ok' }
    if ($NoSetup) {
        $changed = @(git -C $root status --porcelain --untracked-files=all -- . | Where-Object { $statusBefore -notcontains $_ })
        if ($changed.Count -gt 0) {
            $failed += 'release build changed the tree'
            Write-Host '   the release build changed files under LongOrbit (commit the .meta files Unity wrote):'
            $changed | Select-Object -First 15 | ForEach-Object { Write-Host "   $_" }
        } else { Write-Host '   git status unchanged by the release build' }
    }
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
    # The "art" startup step (ArtCatalog): budget 600 ms on Windows. Reported, not failed (a cold disk cache can exceed it once).
    $fullResult = Join-Path $smoke 'smoke_result.json'
    if (Test-Path $fullResult) {
        $steps = (Get-Content $fullResult -Raw | ConvertFrom-Json).startupSteps
        if ($steps -match '(^|, )art (\d+) ms') {
            $artMs = [int]$Matches[2]
            $note = if ($artMs -gt 600) { ' WARNING: over the 600 ms budget' } else { '' }
            Write-Host "   art step: $artMs ms (budget 600 ms)$note"
        }
    }

    if (-not $SkipNoArt) {
        # The same loop with the art switched off (-noart): the procedural look must still render and pass every check.
        $noart = Join-Path $logs 'smoke-noart'
        if (Test-Path $noart) { Remove-Item -Recurse -Force $noart }
        New-Item -ItemType Directory -Force $noart | Out-Null
        Write-Host '== Scripted run: whole loop without the art (-noart)'
        if ((Invoke-Player @('-smoke', "`"$noart`"", '-noart', '-logFile', "`"$noart\player.log`"")) -ne 0) { $failed += 'no-art run' }
        Show-Result (Join-Path $noart 'smoke_result.json')
        $shotsArt = @(Get-ChildItem $smoke -Filter '*.png').Count
        $shotsNoArt = @(Get-ChildItem $noart -Filter '*.png').Count
        if ($shotsNoArt -lt $shotsArt) { $failed += 'no-art screenshots missing'; Write-Host "   only $shotsNoArt of $shotsArt screenshots without the art" }
    }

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

    # v0.31.0: a save file written by an older release, read through the real load path (TryLoad,
    # JsonUtility, the migration chain, FromState), its time away settled and the Refit applied once:
    # the welcome-back summary, the Refit card, then this build's rules and save version in the file
    # it writes (SmokeRunner.Ladders, RunRefitFile). The clock is put two hours after the file's last
    # settlement (-clockoffset), so the time away is the same whatever the day of the run.
    $refitRuns = @(
        @{ Title = 'a v0.29 save updated to this build'; Fixture = 'save_v0.29.0_late.json'; Dir = 'smoke-refit'; Failure = 'refit run' },
        @{ Title = 'a v0.30 save updated to this build'; Fixture = 'save_v0.30.0_late.json'; Dir = 'smoke-refit-v030'; Failure = 'refit v030 run' }
    )
    foreach ($run in $refitRuns) {
        Write-Host "== Scripted run: $($run.Title)"
        $refit = Join-Path $logs $run.Dir
        if (Test-Path $refit) { Remove-Item -Recurse -Force $refit }
        New-Item -ItemType Directory -Force $refit | Out-Null
        $fixture = Join-Path $PSScriptRoot ('Tests\LongOrbit.Core.Tests\Fixtures\' + $run.Fixture)
        if (-not (Test-Path $fixture)) {
            Write-Host "   missing fixture: $fixture"
            $failed += $run.Failure
            continue
        }
        Copy-Item $fixture (Join-Path $refit 'longorbit_save_v1.json')
        $lastSettled = [long]0
        try { $lastSettled = [long](Get-Content $fixture -Raw | ConvertFrom-Json).LastSettledMs } catch { $lastSettled = 0 }
        $offset = 0
        if ($lastSettled -gt 0) { $offset = $lastSettled + 7200000 - [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds() }
        if ((Invoke-Player @('-smoke-refit', "`"$refit`"", '-clockoffset', "$offset", '-logFile', "`"$refit\player_refit.log`"")) -ne 0) { $failed += $run.Failure }
        Show-Result (Join-Path $refit 'result_refit.json')
    }
} else {
    $failed += 'no built player'
}

Write-Host ''
if ($failed.Count -eq 0) { Write-Host 'ALL CHECKS PASSED'; exit 0 }
Write-Host ('FAILED: ' + ($failed -join ', '))
exit 1
