<# Registers (or replaces) the Windows scheduled task "KingmakerCoopOvernight" that runs overnight.ps1 every night.
   register-task.ps1 [-At 01:00] [-Config <path>] [-Remove]
   Runs as the current user, only while logged on (the game needs the desktop), wakes the PC, and never starts a second
   copy of itself. Run it from the repo checkout on the PC. Do not register while a soak is running by hand: the script
   skips a night when a game process is already up, but the task would also try tomorrow. #>
param([string]$At = "01:00", [string]$Config = "D:\kingmaker-coop\local\overnight\config.json", [switch]$Remove)
$name = "KingmakerCoopOvernight"
if ($Remove) { Unregister-ScheduledTask -TaskName $name -Confirm:$false; exit 0 }
$script = Join-Path $PSScriptRoot "overnight.ps1"
$action = New-ScheduledTaskAction -Execute "powershell.exe" -Argument "-NoProfile -ExecutionPolicy Bypass -File `"$script`" -Config `"$Config`""
$trigger = New-ScheduledTaskTrigger -Daily -At $At
$settings = New-ScheduledTaskSettingsSet -WakeToRun -MultipleInstances IgnoreNew -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 12) -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries
Register-ScheduledTask -TaskName $name -Action $action -Trigger $trigger -Settings $settings -Force | Out-Null
Get-ScheduledTask -TaskName $name | Select-Object TaskName, State
