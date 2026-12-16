param([string]$Local, [int]$Pair, [string]$Id, [string]$Dll, [string]$Scenarios, [string]$Lag = '', [int]$TimeoutMin = 9,
      [string]$RestoreDll = $env:KC_RESTORE_DLL, [int]$SilentMin = 6, [string]$Testfx = $env:KC_TESTFX, [string]$TestfxPairs = $env:KC_TESTFX_PAIRS)
# Runs scenarios on one test pair only (1: copies a/b, autotest; 2: c/d, autotest2; 3: e/f, autotest3) and leaves the
# other copies alone. Each copy gets the build, the master switches file and the built fixtures; afterwards the copies
# are closed, lag.txt removed and, with -RestoreDll (or KC_RESTORE_DLL), the standing build put back.
. "$PSScriptRoot\watchdog.ps1"
$l = ($Local -replace '/', '\').TrimEnd('\')   # Process.Path has backslashes: a forward-slash -Local matched no copy (PC, 2026-12-09)
$names = @{ 1 = 'a', 'b'; 2 = 'c', 'd'; 3 = 'e', 'f' }[$Pair]
$dir = if ($Pair -eq 1) { "$l\autotest" } else { "$l\autotest$Pair" }
function Copies { Get-Process Kingmaker -ErrorAction SilentlyContinue | Where-Object { $x = $_.Path; $names | Where-Object { $x -and ([IO.Path]::GetFullPath($x) -eq [IO.Path]::GetFullPath("$l\kc-test-$_\Kingmaker.exe")) } } }
if ($Pair -eq 1 -and (Test-Path "$l\inject-run.ps1")) { & "$l\inject-run.ps1" }   # the PC's own jobs slipped in between runs
if (Test-Path "$l\fixfx.py") { python "$l\fixfx.py" | Out-Null }
try {
    Copies | Stop-Process -Force; Start-Sleep 3
    foreach ($f in 'run.txt', 'host.txt') { if (Test-Path "$dir\$f") { Remove-Item -LiteralPath "$dir\$f" } }
    if ($Lag) { Set-Content "$dir\lag.txt" $Lag }
    # lighter graphics for the test copies (src/Testfx.cs): KC_TESTFX='fps 30;quality 0;shadows off;audio off'; none: the game's own
    # KC_TESTFX_PAIRS=2: only those pairs get it, so one run compares chunk minutes with and without (an A/B)
    if ($TestfxPairs -and (($TestfxPairs -split ',') -notcontains "$Pair")) { $Testfx = '' }
    if ($Testfx) { Set-Content "$dir\testfx.txt" ($Testfx -split ';' | ForEach-Object { $_.Trim() }) } elseif (Test-Path "$dir\testfx.txt") { Remove-Item -LiteralPath "$dir\testfx.txt" }
    foreach ($n in $names) {
        $g = "$l\kc-test-$n"
        Copy-Item $Dll "$g\Mods\KingmakerCoop\KingmakerCoop.dll" -Force
        Copy-Item "$l\switches-master.txt" "$g\Mods\KingmakerCoop\switches.txt" -Force   # a scenario that stops half-way must not leave the next run with every switch off
        Remove-Item -LiteralPath "$g\Mods\KingmakerCoop\switches.txt.before" -ErrorAction SilentlyContinue   # nightly 2026-12-13: a left-over before-file is put back at start and wins over the master file
        New-Item -ItemType Directory -Force "$l\old-saves\$Id\$n" | Out-Null
        Get-ChildItem -LiteralPath "$g\KcSaves-$Pair" -File | Where-Object Name -ne 'Manual_11_Coop_sync_party.zks' | Move-Item -Destination "$l\old-saves\$Id\$n" -Force
        Get-ChildItem "$l\fixtures\built\*.zks" -ErrorAction SilentlyContinue | Copy-Item -Destination "$g\KcSaves-$Pair" -Force
        Start-Process "$g\Kingmaker.exe" -WorkingDirectory $g -ArgumentList '-logFile', "$l\logs\$n-$Id.log", '-screen-fullscreen', '0', '-screen-width', '1024', '-screen-height', '768'   # windowed whatever the shared registry setting says (the owner's Steam game uses it too), 2026-12-11
    }
    $end = (Get-Date).AddMinutes(5)
    # PC job 2026-12-16-hollow-rerun: the first chunk on each pair stopped here with "Cannot find path ...\logs\a-<id>.log" (the
    # game had not made its log 3 s after the start). Select-String on a missing path is a terminating error inside try{},
    # whatever -ErrorAction says, and it ended the chunk before any step: test the path first (fullsuite --selftest checks it).
    do { Start-Sleep 3; $r = @($names | Where-Object { $lg = "$l\logs\$_-$Id.log"; (Test-Path -LiteralPath $lg) -and (Select-String -LiteralPath $lg -SimpleMatch 'Not in a game' -Quiet -ErrorAction SilentlyContinue) }).Count } until ($r -eq 2 -or (Get-Date) -gt $end)
    "booted $r"; Start-Sleep 10
    Set-Content "$dir\run.txt" $(if ($Scenarios -match '^\s*[a-z0-9-]+(\s*,\s*[a-z0-9-]+)*\s*$') { "$Id`nscenarios: $($Scenarios.Trim())" } else { "$Id`n$Scenarios" })   # q886x030: a one-line script is a script, only a bare name list is a list
    $res = "$dir\result-$Id.txt"
    $how = Wait-BotRun -Result $res -AutoDir $dir -Id $Id -Logs ($names | ForEach-Object { "$l\logs\$_-$Id.log" }) -TimeoutMin $TimeoutMin -Copies 2 -Alive { Copies } -SilentMin $SilentMin
    $how | Where-Object { $_ -notin 'result', 'limit', 'closed', 'gaveup', 'frozen' }
    "alive $(@(Copies).Count)"
    if (Test-Path $res) { Get-Content $res -TotalCount 1; Select-String -Path $res -Pattern '^SCENARIO |^FAIL' | ForEach-Object { $_.Line } } else { 'no result file' }
    foreach ($n in $names) { $lg = "$l\logs\$n-$Id.log"; if (-not (Test-Path -LiteralPath $lg)) { "$n made no log" } elseif (Select-String -LiteralPath $lg -SimpleMatch 'Crash!!!' -Quiet) { "$n CRASHED" } }
} finally {
    Copies | ForEach-Object { [void]$_.CloseMainWindow() }; Start-Sleep 8; Copies | Stop-Process -Force
    if (Test-Path "$dir\lag.txt") { Remove-Item -LiteralPath "$dir\lag.txt" }
    if ($RestoreDll -and (Test-Path $RestoreDll)) { foreach ($n in $names) { Copy-Item $RestoreDll "$l\kc-test-$n\Mods\KingmakerCoop\KingmakerCoop.dll" -Force } }
}
