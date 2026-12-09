# Dot-sourced by onepair.ps1 and tablerun.ps1: waits for a bot run to end and ends it early when it never will.
# The full-suite run of 2026-12-09 lost about 4.9 h of chunk time to chunks that sat until their time limit: the host's
# game had frozen (its log stopped 3-8 min into the chunk, while the limit was 32-52 min), and the joined copy's bot had
# already given up ("the session ended (no automatic reconnect within 300 s)", written to done-<id>-<pid>.txt).
# Every copy's mod logs at least every 10 s while its game runs (RNG diagnostics, snapshot notes, held-step notes), so
# a log that has not grown for SilentMin minutes means a frozen game.
function Wait-BotRun {
    param([string]$Result, [string]$AutoDir, [string]$Id, [string[]]$Logs, [int]$TimeoutMin, [int]$Copies, [scriptblock]$Alive,
          [int]$SilentMin = 6, [int]$GiveUpGraceSec = 60)
    $end = (Get-Date).AddMinutes($TimeoutMin); $gaveUp = $null
    while ($true) {
        Start-Sleep 5
        if ((Test-Path $Result) -and (Get-Content $Result -TotalCount 1) -match 'finished|stopped') { return 'result' }
        if ((Get-Date) -gt $end) { "time limit reached ($TimeoutMin min)"; return 'limit' }
        if (@(& $Alive).Count -lt $Copies) { "watchdog: a copy closed"; return 'closed' }
        # a joined copy's bot gave up on the host: give the host a minute to write its own result, then stop
        $done = Get-ChildItem "$AutoDir\done-$Id-*.txt" -ea 0 | Where-Object { (Get-Content -Raw $_.FullName) -match 'stopped early' }
        if ($done -and -not $gaveUp) { $gaveUp = Get-Date }
        if ($gaveUp -and ((Get-Date) - $gaveUp).TotalSeconds -gt $GiveUpGraceSec) { "watchdog: a copy's bot stopped early ($(@($done)[0].Name)) and the host wrote no result in $GiveUpGraceSec s"; return 'gaveup' }
        foreach ($log in $Logs) {
            $f = Get-Item -LiteralPath $log -ea 0
            if ($f -and ((Get-Date) - $f.LastWriteTime).TotalMinutes -gt $SilentMin) { "watchdog: $($f.Name) has been silent for $SilentMin min (frozen game)"; return 'frozen' }
        }
    }
}
