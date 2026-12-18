param([string]$Local, [string]$Id, [string]$Dll, [string]$Scenarios = 'n-join,n-drop,n-pause', [int]$TimeoutMin = 8, [int]$Size = 4,
      [switch]$Fixtures, [string]$Lag = '', [string]$RestoreDll = $env:KC_RESTORE_DLL, [int]$SilentMin = 6, [string]$Testfx = $env:KC_TESTFX)
# One table of up to four (copies a-d, one shared autotest folder, port 7777). Copies c and d are pointed at the shared
# folder through their autotest junction for the run and back at autotest2 afterwards; table.txt is removed again.
. "$PSScriptRoot\watchdog.ps1"
$l = ($Local -replace '/', '\').TrimEnd('\'); $names = @('a','b','c','d')[0..($Size - 1)]
function Set-Bot($n, $target) { $j = "$l\kc-test-$n\Mods\KingmakerCoop\autotest"; if ((Get-Item -LiteralPath $j).LinkType -ne 'Junction') { throw "$j is not a junction" }; [IO.Directory]::Delete($j, $false); New-Item -ItemType Junction -Path $j -Target $target | Out-Null }
function Copies { Get-Process Kingmaker -ea 0 | Where-Object { $x = $_.Path; $names | Where-Object { $x -and ([IO.Path]::GetFullPath($x) -eq [IO.Path]::GetFullPath("$l\kc-test-$_\Kingmaker.exe")) } } }
if (Test-Path "$l\fixfx.py") { python "$l\fixfx.py" | Out-Null }
if (Test-Path "$l\inject-run.ps1") { & "$l\inject-run.ps1" }
try {
  Copies | Stop-Process -Force; Start-Sleep 3
  foreach ($f in 'run.txt','host.txt') { if (Test-Path "$l\autotest\$f") { Remove-Item -LiteralPath "$l\autotest\$f" } }
  if ($Size -ge 3) { Set-Bot c "$l\autotest" }; if ($Size -ge 4) { Set-Bot d "$l\autotest" }
  Set-Content "$l\autotest\table.txt" "size $Size"
  if ($Lag) { Set-Content "$l\autotest\lag.txt" $Lag } elseif (Test-Path "$l\autotest\lag.txt") { Remove-Item -LiteralPath "$l\autotest\lag.txt" }   # shared folder: every copy reads it at session start (lag-four-home-4)
  if ($Testfx) { Set-Content "$l\autotest\testfx.txt" ($Testfx -split ';' | ForEach-Object { $_.Trim() }) } elseif (Test-Path "$l\autotest\testfx.txt") { Remove-Item -LiteralPath "$l\autotest\testfx.txt" }
  foreach ($n in $names) {
    $g = "$l\kc-test-$n"; $p = (Get-Content "$g\Mods\KingmakerCoop\pair.txt").Trim()
    Copy-Item $Dll "$g\Mods\KingmakerCoop\KingmakerCoop.dll" -Force
    Copy-Item "$l\switches-master.txt" "$g\Mods\KingmakerCoop\switches.txt" -Force
    Remove-Item -LiteralPath "$g\Mods\KingmakerCoop\switches.txt.before" -ErrorAction SilentlyContinue   # nightly 2026-12-13: a left-over before-file is put back at start and wins over the master file
    New-Item -ItemType Directory -Force "$l\old-saves\$Id\$n" | Out-Null
    Get-ChildItem -LiteralPath "$g\KcSaves-$p" -File | Where-Object Name -ne 'Manual_11_Coop_sync_party.zks' | Move-Item -Destination "$l\old-saves\$Id\$n" -Force
    if ($Fixtures) { Get-ChildItem "$l\fixtures\built\*.zks" -ea 0 | Copy-Item -Destination "$g\KcSaves-$p" -Force }
    Start-Process "$g\Kingmaker.exe" -WorkingDirectory $g -ArgumentList '-logFile', "$l\logs\$n-$Id.log", '-screen-fullscreen', '0', '-screen-width', '1024', '-screen-height', '768'   # windowed whatever the shared registry setting says (the owner's Steam game uses it too), 2026-12-11
  }
  $end = (Get-Date).AddMinutes(5)
  # a log the game has not made yet is tested first: Select-String on a missing path ends the script inside try{} (onepair.ps1, 2026-12-16)
  do { Start-Sleep 3; $r = @($names | Where-Object { $lg = "$l\logs\$_-$Id.log"; (Test-Path -LiteralPath $lg) -and (Select-String -LiteralPath $lg -SimpleMatch 'Not in a game' -Quiet -ea 0) }).Count } until ($r -eq $Size -or (Get-Date) -gt $end)
  "booted $r"; Start-Sleep 10
  Set-Content "$l\autotest\run.txt" $(if ($Scenarios -match '^\s*[a-z0-9-]+(\s*,\s*[a-z0-9-]+)*\s*$') { "$Id`nscenarios: $($Scenarios.Trim())" } else { "$Id`n$Scenarios" })   # q886x030: a one-line script is a script, only a bare name list is a list
  $res = "$l\autotest\result-$Id.txt"
  $how = Wait-BotRun -Result $res -AutoDir "$l\autotest" -Id $Id -Logs ($names | ForEach-Object { "$l\logs\$_-$Id.log" }) -TimeoutMin $TimeoutMin -Copies $Size -Alive { Copies } -SilentMin $SilentMin
  $how | Where-Object { $_ -notin 'result', 'limit', 'closed', 'gaveup', 'frozen' }
  if (Test-Path $res) { Get-Content $res -TotalCount 1; Select-String -Path $res -Pattern '^SCENARIO |^TABLE|^FAIL|^SKIP' | ForEach-Object { $_.Line } } else { 'no result file' }
} finally {
  Copies | ForEach-Object { [void]$_.CloseMainWindow() }; Start-Sleep 8; Copies | Stop-Process -Force; Start-Sleep 2
  foreach ($f in 'table.txt','run.txt','lag.txt') { if (Test-Path "$l\autotest\$f") { Remove-Item -LiteralPath "$l\autotest\$f" } }
  if ($Size -ge 3) { Set-Bot c "$l\autotest2" }; if ($Size -ge 4) { Set-Bot d "$l\autotest2" }
  if ($RestoreDll -and (Test-Path $RestoreDll)) { foreach ($n in $names) { Copy-Item $RestoreDll "$l\kc-test-$n\Mods\KingmakerCoop\" -Force } }
  "restored; table.txt present: $(Test-Path "$l\autotest\table.txt")"
}
