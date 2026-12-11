<# Registers (or removes) the Windows scheduled task "KingmakerCoopPcQueue": starts pcqueue.py run at logon, restarts it
   when it stops, never two copies. Everything it needs is under D:. It creates local\pcqueue\HOLD first, so the runner
   starts nothing until `python tools\pcqueue\pcqueue.py release` (do that after the old queue has finished).
   install.ps1 [-Config D:\kingmaker-coop\local\pcqueue\config.json] [-Python python] [-Remove]
   Run after `pcqueue.py check` says ok. The game needs the desktop, so the task runs only while the owner is logged on. #>
param([string]$Config = "D:\kingmaker-coop\local\pcqueue\config.json", [string]$Python = "python", [switch]$Remove)
$name = "KingmakerCoopPcQueue"
if ($Remove) { Unregister-ScheduledTask -TaskName $name -Confirm:$false; exit 0 }
$pq = Split-Path $Config
New-Item -ItemType Directory -Force $pq | Out-Null
if (-not (Test-Path (Join-Path $pq "HOLD"))) { Set-Content (Join-Path $pq "HOLD") "held by install.ps1 $(Get-Date -Format s); release after the old queue finishes" }
$script = Join-Path $PSScriptRoot "pcqueue.py"
$action = New-ScheduledTaskAction -Execute $Python -Argument "`"$script`" run --config `"$Config`"" -WorkingDirectory (Split-Path (Split-Path $PSScriptRoot))
$trigger = New-ScheduledTaskTrigger -AtLogOn -User "$env:USERDOMAIN\$env:USERNAME"   # this user only: a trigger for any user needs admin
$settings = New-ScheduledTaskSettingsSet -MultipleInstances IgnoreNew -RestartCount 999 -RestartInterval (New-TimeSpan -Minutes 1) -ExecutionTimeLimit ([TimeSpan]::Zero) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Force | Out-Null
Get-ScheduledTask -TaskName $name | Select-Object TaskName, State
Write-Host "Registered. HOLD is in place: nothing runs until pcqueue.py release. Start now with: Start-ScheduledTask $name"
