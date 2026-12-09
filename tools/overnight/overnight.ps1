<#
Nightly run on the Windows test PC (docs/overnight.md). Meant to be started by Task Scheduler (register-task.ps1),
also fine by hand. Steps: pull main into its own worktree, build with the real game dlls, run the game-free suite,
run the scenarios through tools/fullsuite/fullsuite.py (a fast run with the stable tier; a full run on the config's
fullsuiteFullDay, default Sunday, or with -Full), then start as many test copies as free memory allows (2 to 4) for a
soak on that table, and write a summary to <repo>\local\overnight\<date>\summary.md (copied to local\overnight\latest.md
and latest.json). The summary is written whatever fails; its first line says GREEN, RED or SKIPPED.

  overnight.ps1 [-Config path] [-DryRun] [-Force] [-NoGame] [-Full]
    -Full    run every scenario tonight (fullsuite.py --full) whatever the day
    -DryRun  read the config, check every path, say how many copies memory allows, do nothing else
    -Force   run although a game process is already running (never use while a soak runs: it would be disturbed)
    -NoGame  only pull, build and run the game-free suite

It never touches the real game install or saves: only the test copies in the config. Not yet run on the PC.
#>
param(
  [string]$Config = "D:\kingmaker-coop\local\overnight\config.json",
  [switch]$DryRun, [switch]$Force, [switch]$NoGame, [switch]$Full
)
$ErrorActionPreference = "Continue"
$cfg = Get-Content -Raw $Config | ConvertFrom-Json
$stamp = Get-Date -Format "yyyy-MM-dd"
$root = Join-Path $cfg.repo "local\overnight"
$out = Join-Path $root $stamp
$work = Join-Path $root "main-checkout"
$py = if ($cfg.python) { $cfg.python } else { "python" }   # python3 is the Store stub on Windows
$script:started = @()
$script:notes = New-Object System.Collections.ArrayList
$script:red = New-Object System.Collections.ArrayList
$script:sections = [ordered]@{}

function Log($m) { $l = "{0} {1}" -f (Get-Date -Format "HH:mm:ss"), $m; Write-Host $l; if (Test-Path $out) { Add-Content (Join-Path $out "run.log") $l } }
function Red($m) { [void]$script:red.Add($m); Log "RED: $m" }
function Bash($cmd, $logName) {
  # Runs a command line in Git Bash inside the worktree with Mono on PATH; returns the exit code; output to a log file.
  # The command goes through a .sh file: Windows PowerShell 5.1 drops the double quotes of a native argument.
  # Windows PowerShell 5.1 has no scriptblock form of -replace, so the drive letter is handled by hand.
  function ToBashPath($p) { $p = $p -replace '\\', '/'; if ($p -match '^[A-Za-z]:') { $p = '/' + $p.Substring(0, 1).ToLower() + $p.Substring(2) }; return $p }
  $mono = ToBashPath $cfg.monoBin
  $w = ToBashPath $work
  $sh = Join-Path $out "step.sh"
  $body = "export COOP_PYTHON=$py`nexport PATH=`"$mono`":`"`$PATH`"`ncd `"$w`"`n$cmd`n"
  [IO.File]::WriteAllText($sh, $body, (New-Object Text.UTF8Encoding($false)))
  $lf = Join-Path $out $logName
  & $cfg.bash ($sh -replace '\\', '/') *> $lf
  return $LASTEXITCODE
}
function FreeGB { [math]::Round((Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB, 1) }
function CopiesWanted {
  $n = [math]::Floor(((FreeGB) - $cfg.reserveGB) / $cfg.perCopyGB)
  return [int][math]::Max($cfg.minCopies, [math]::Min([math]::Min($cfg.maxCopies, $cfg.copies.Count), $n))
}
function Write-Summary($verdict) {
  $lines = New-Object System.Collections.ArrayList
  [void]$lines.Add("$verdict overnight $stamp")
  [void]$lines.Add("")
  if ($script:red.Count) { [void]$lines.Add("Red flags:"); foreach ($r in $script:red) { [void]$lines.Add("- $r") }; [void]$lines.Add("") }
  foreach ($k in $script:sections.Keys) { [void]$lines.Add("## $k"); [void]$lines.Add($script:sections[$k]); [void]$lines.Add("") }
  if ($script:notes.Count) { [void]$lines.Add("Notes:"); foreach ($n in $script:notes) { [void]$lines.Add("- $n") } }
  $text = ($lines -join "`r`n")
  Set-Content -Path (Join-Path $out "summary.md") -Value $text -Encoding UTF8
  Copy-Item (Join-Path $out "summary.md") (Join-Path $root "latest.md") -Force
  $json = [ordered]@{ date = $stamp; verdict = $verdict; red = @($script:red); folder = $out } | ConvertTo-Json
  Set-Content -Path (Join-Path $root "latest.json") -Value $json -Encoding UTF8
}
function Tail($path, $n) { if (Test-Path $path) { (Get-Content $path -Tail $n) -join "`r`n" } else { "(no $path)" } }

function Wait-Result($pattern, $sinceTime, $timeoutMin) {
  $end = (Get-Date).AddMinutes($timeoutMin)
  while ((Get-Date) -lt $end) {
    $f = Get-ChildItem $cfg.tableDir -Filter $pattern -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -gt $sinceTime } | Sort-Object LastWriteTime | Select-Object -Last 1
    if ($f) { Start-Sleep -Seconds 5; return $f.FullName }
    Start-Sleep -Seconds 20
  }
  return $null
}

# --- checks -------------------------------------------------------------------------------------------------------
$problems = @()
foreach ($p in @($cfg.repo, $cfg.bash, $cfg.managed, $cfg.harmony, $cfg.umm, $cfg.tableDir)) { if (-not (Test-Path $p)) { $problems += "missing: $p" } }
foreach ($c in $cfg.copies) { if (-not (Test-Path $c.modDir)) { $problems += "missing mod folder: $($c.modDir)" }; if (-not (Test-Path $c.exe)) { $problems += "missing exe: $($c.exe)" } }
$want = CopiesWanted
Write-Host ("free memory {0} GB -> {1} copies" -f (FreeGB), $want)
if ($DryRun) { if ($problems) { $problems | ForEach-Object { Write-Host $_ }; exit 1 } else { Write-Host "dry run ok"; exit 0 } }

New-Item -ItemType Directory -Force $out | Out-Null
if ($problems) { $problems | ForEach-Object { Red $_ }; Write-Summary "RED"; exit 1 }
# Wait for a running game (a soak or a hand-started test) instead of disturbing it; give up after waitBusyMinutes.
$waitMin = if ($null -ne $cfg.waitBusyMinutes) { $cfg.waitBusyMinutes } else { 180 }
$busy = Get-Process -Name $cfg.gameProcessName -ErrorAction SilentlyContinue
if ($busy -and -not $Force -and -not $NoGame) {
  $until = (Get-Date).AddMinutes($waitMin)
  while ($busy -and (Get-Date) -lt $until) { Start-Sleep -Seconds 60; $busy = Get-Process -Name $cfg.gameProcessName -ErrorAction SilentlyContinue }
  if ($busy) {
    [void]$script:notes.Add("A game process was still running after $waitMin min; this night's run was skipped so it is not disturbed.")
    Write-Summary "SKIPPED"; exit 0
  }
  Log "game process gone, starting"
}

try {
  # --- pull and build ---------------------------------------------------------------------------------------------
  Log "fetch main"
  & git -C $cfg.repo fetch origin main 2>&1 | Out-Null
  if (-not (Test-Path $work)) { & git -C $cfg.repo worktree add --detach $work origin/main 2>&1 | Out-Null }
  else { & git -C $work checkout -qf --detach origin/main 2>&1 | Out-Null }
  $sha = (& git -C $work rev-parse --short HEAD).Trim()
  $script:sections["Build"] = "main at $sha"
  $regen = if ($cfg.skipRegen) { "COOP_SKIP_REGEN=1 " } else { "" }
  $code = Bash "$regen tools/build-mcs.sh `"$($cfg.managed -replace '\\','/')`" `"$($cfg.harmony -replace '\\','/')`" `"$($cfg.umm -replace '\\','/')`"" "build.log"
  $dll = Join-Path $work "bin\mcs\KingmakerCoop.dll"
  if ($code -ne 0 -or -not (Test-Path $dll)) { Red "build failed (exit $code), main $sha"; $script:sections["Build"] += "`r`n" + (Tail (Join-Path $out "build.log") 15); Write-Summary "RED"; exit 1 }
  $script:sections["Build"] += "`r`n" + (Tail (Join-Path $out "build.log") 4)

  # --- game-free suite ---------------------------------------------------------------------------------------------
  Log "game-free suite"
  $code = Bash "tools/test-quiet.sh" "suite.log"
  $script:sections["Game-free suite"] = Tail (Join-Path $out "suite.log") 12
  if ($code -ne 0) { Red "game-free suite failed (exit $code)" }
  if ($NoGame) { Write-Summary $(if ($script:red.Count) { "RED" } else { "GREEN" }); exit 0 }

  # --- scenario suite through the runner (owner, 2026-12-09: fast runs by default) -------------------------------
  # fullsuite.py starts and stops its own pairs and tables, so it runs before the soak's table is started. Config:
  # "suite": "table" keeps the old "include all" on the soak table instead; "fullsuiteFullDay" (default Sunday) is the
  # weekday of the full run; "fullsuiteEnv" ({"KC_RESTORE_DLL": "...", "KC_TESTFX": "..."}) is passed to the runner.
  # times.tsv and tested-ref.txt carry over from night to night in local\overnight\fullsuite-state.
  $useRunner = $cfg.suite -ne "table"
  if ($useRunner) {
    $fullDay = if ($cfg.fullsuiteFullDay) { $cfg.fullsuiteFullDay } else { "Sunday" }
    $isFull = $Full -or ((Get-Date).DayOfWeek.ToString() -eq $fullDay)
    $kind = if ($isFull) { "full" } else { "fast" }
    $state = Join-Path $root "fullsuite-state"
    $fsOut = Join-Path $out "fullsuite"
    New-Item -ItemType Directory -Force $state, $fsOut | Out-Null
    foreach ($f in "times.tsv", "tested-ref.txt") { if (Test-Path (Join-Path $state $f)) { Copy-Item (Join-Path $state $f) $fsOut -Force } }
    $env:KC_ROOT = $cfg.repo
    $env:KC_LOCAL = Join-Path $cfg.repo "local"
    $env:KC_OUT = "overnight\$stamp\fullsuite"
    $env:KC_PREFIX = "night"
    $env:KC_TIER = if ($isFull) { "full" } else { "stable" }
    if ($cfg.fullsuiteEnv) { foreach ($p in $cfg.fullsuiteEnv.PSObject.Properties) { Set-Item -Path ("env:" + $p.Name) -Value ([string]$p.Value) } }
    Log "scenario suite: $kind run through fullsuite.py"
    & $py (Join-Path $work "tools\fullsuite\fullsuite.py") $dll *> (Join-Path $out "fullsuite.log")
    foreach ($f in "times.tsv", "tested-ref.txt") { if (Test-Path (Join-Path $fsOut $f)) { Copy-Item (Join-Path $fsOut $f) $state -Force } }
    $sum = Join-Path $fsOut "summary.md"
    if (-not (Test-Path (Join-Path $fsOut "finished.txt"))) { Red "scenario suite ($kind): the runner did not finish (see fullsuite.log)" }
    if (Test-Path $sum) {
      $text = Get-Content $sum
      $sec = ""; $bad = 0
      foreach ($l in $text) { if ($l -match '^## ') { $sec = $l } elseif ($l -match '^- ' -and ($sec -eq '## FAIL' -or $sec -eq '## HUNG-OR-CRASHED')) { $bad++ } }
      $script:sections["Scenario suite ($kind run)"] = ($text | Select-Object -First 40) -join "`r`n"
      if ($bad) { Red "scenario suite ($kind): $bad scenario(s) failed, hung or crashed (see fullsuite\summary.md)" }
    } else { $script:sections["Scenario suite ($kind run)"] = Tail (Join-Path $out "fullsuite.log") 20 }
  }

  # --- the table ---------------------------------------------------------------------------------------------------
  $n = CopiesWanted
  Log "table of $n copies (free memory $(FreeGB) GB)"
  $copies = @($cfg.copies | Select-Object -First $n)
  Remove-Item (Join-Path $cfg.tableDir "lag.txt") -ErrorAction SilentlyContinue
  Set-Content (Join-Path $cfg.tableDir "table.txt") "size $n"
  foreach ($c in $copies) {
    Copy-Item $dll (Join-Path $c.modDir "KingmakerCoop.dll") -Force
    Set-Content (Join-Path $c.modDir "autotest\enable.txt") "on" -ErrorAction SilentlyContinue
  }
  # Saves: each copy with a saveDir keeps only $cfg.keepSave there; the rest is moved to local\old-saves\night<date>\<copy>
  # and the fixture saves from fixturesDir are copied in. Nothing is deleted.
  if ($cfg.keepSave) {
    foreach ($c in $copies) {
      if (-not $c.saveDir -or -not (Test-Path $c.saveDir)) { continue }
      $park = Join-Path $cfg.repo ("local\old-saves\night$stamp\" + $c.name)
      New-Item -ItemType Directory -Force $park | Out-Null
      Get-ChildItem $c.saveDir -File | Where-Object { $_.Name -ne $cfg.keepSave } | Move-Item -Destination $park -Force
      if ($cfg.fixturesDir -and (Test-Path $cfg.fixturesDir)) { Copy-Item (Join-Path $cfg.fixturesDir "*") $c.saveDir -Force }
    }
  }
  foreach ($c in $copies) {
    $p = Start-Process -FilePath $c.exe -WorkingDirectory (Split-Path $c.exe) -PassThru
    $script:started += $p.Id
    Start-Sleep -Seconds 20
  }
  Log "copies started, waiting $($cfg.startupSeconds) s"
  Start-Sleep -Seconds $cfg.startupSeconds
  $script:sections["Table"] = "$n copies; main $sha"

  # --- scenario suite on the soak table (only with "suite": "table") ------------------------------------------------
  if (-not $useRunner) {
  $t0 = Get-Date
  $id = "night" + (Get-Date -Format "MMddHHmm")
  Set-Content (Join-Path $cfg.tableDir "run.txt") ("$id`ninclude all")
  Log "scenario suite $id"
  $res = Wait-Result "result-$id.txt" $t0.AddSeconds(-5) $cfg.suiteTimeoutMinutes
  if (-not $res) { Red "scenario suite: no result within $($cfg.suiteTimeoutMinutes) min"; $script:sections["Scenario suite"] = "no result" }
  else {
    $copyTo = Join-Path $out (Split-Path $res -Leaf); Copy-Item $res $copyTo -Force
    $sumFile = Join-Path $out "scenario-summary.txt"
    $old = Get-ChildItem $root -Recurse -Filter "result-night*.txt" -ErrorAction SilentlyContinue | Where-Object { $_.FullName -ne $copyTo } | Sort-Object LastWriteTime | Select-Object -Last 1
    $oldArg = if ($old) { "--old `"$($old.FullName -replace '\\','/')`"" } else { "" }
    $code = Bash "tools/gamerun.sh summary `"$($copyTo -replace '\\','/')`" $oldArg" "scenario-summary.txt"
    $script:sections["Scenario suite"] = (Tail $sumFile 40)
    if ($code -ne 0) { Red "scenario suite has failed steps or regressions (see summary)" }
  }
  }

  # --- soak --------------------------------------------------------------------------------------------------------
  $t1 = Get-Date
  Set-Content (Join-Path $cfg.tableDir "run.txt") "soak: $($cfg.soakMinutes) $($cfg.soakOptions)"
  Log "soak of $($cfg.soakMinutes) min"
  $res = Wait-Result "result-soak-*.txt" $t1.AddSeconds(-5) ($cfg.soakMinutes + 45)
  if (-not $res) { Red "soak: no result within $($cfg.soakMinutes + 45) min"; $script:sections["Soak"] = "no result" }
  else {
    $copyTo = Join-Path $out (Split-Path $res -Leaf); Copy-Item $res $copyTo -Force
    $rep = Join-Path $out "soak-report.txt"
    $prev = Get-ChildItem $root -Recurse -Filter "result-soak-*.txt" -ErrorAction SilentlyContinue | Where-Object { $_.FullName -ne $copyTo } | Sort-Object LastWriteTime | Select-Object -Last 1
    $prevArg = if ($prev) { "`"$($prev.FullName -replace '\\','/')`"" } else { "" }
    $code = Bash "$py tools/soak-report.py $prevArg `"$($copyTo -replace '\\','/')`"" "soak-report.txt"
    $script:sections["Soak"] = (Tail $rep 60)
    if ($code -ne 0) { Red "soak has RED FLAGS (see report)" }
  }

  # --- random play on the fixtures (docs/soak.md, "Random play"; only with fuzzMinutes in the config) ----------------
  if ($cfg.fuzzMinutes -and [int]$cfg.fuzzMinutes -gt 0) {
    $t2 = Get-Date
    $fuzzOpts = if ($cfg.fuzzOptions) { $cfg.fuzzOptions } else { "seed $((Get-Date).DayOfYear) fuzz guard go-on check-every 3" }
    if ($fuzzOpts -notmatch '(^| )fuzz( |$)') { $fuzzOpts = "fuzz $fuzzOpts" }
    Set-Content (Join-Path $cfg.tableDir "run.txt") "soak: $($cfg.fuzzMinutes) $fuzzOpts"
    Log "random play of $($cfg.fuzzMinutes) min: $fuzzOpts"
    $res = Wait-Result "result-soak-*.txt" $t2.AddSeconds(-5) ([int]$cfg.fuzzMinutes + 45)
    if (-not $res) { Red "random play: no result within $([int]$cfg.fuzzMinutes + 45) min"; $script:sections["Random play"] = "no result" }
    else {
      $copyTo = Join-Path $out ("fuzz-" + (Split-Path $res -Leaf)); Copy-Item $res $copyTo -Force
      $id = (Split-Path $res -Leaf) -replace '^result-','' -replace '\.txt$',''
      $desyncs = @(Get-ChildItem $cfg.tableDir -Filter "desync-$id-*.txt" -ErrorAction SilentlyContinue)
      foreach ($d in $desyncs) { Copy-Item $d.FullName (Join-Path $out $d.Name) -Force }
      $rep = Join-Path $out "fuzz-report.txt"
      $code = Bash "$py tools/soak-report.py `"$($copyTo -replace '\\','/')`"" "fuzz-report.txt"
      $script:sections["Random play"] = "desync reports: $($desyncs.Count)`n" + (Tail $rep 60)
      if ($desyncs.Count -gt 0) { Red "random play: $($desyncs.Count) desync report(s) (copied beside the summary)" }
      elseif ($code -ne 0) { Red "random play has RED FLAGS (see fuzz-report.txt)" }
    }
  }
}
catch { Red "script error: $($_.Exception.Message)" }
finally {
  foreach ($id in $script:started) { Stop-Process -Id $id -ErrorAction SilentlyContinue }
  Get-ChildItem $root -Directory | Where-Object { $_.Name -match '^\d{4}-\d\d-\d\d$' -and $_.LastWriteTime -lt (Get-Date).AddDays(-$cfg.keepDays) } | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue
  if (-not (Test-Path (Join-Path $out "summary.md")) -or $script:sections.Count) { Write-Summary $(if ($script:red.Count) { "RED" } else { "GREEN" }) }
}
