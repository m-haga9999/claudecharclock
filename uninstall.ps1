# Removes Clawd Clock: the program, its Start menu shortcut, settings and startup entry.
$name = 'Clawd ' + [char]0x6642 + [char]0x8A08   # "Clawd 時計"
Get-Process ClawdClock -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 500
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) "$name.lnk") -ErrorAction SilentlyContinue
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name ClawdClock -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:LOCALAPPDATA 'ClawdClock') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:LOCALAPPDATA 'Programs\ClawdClock') -Recurse -Force -ErrorAction SilentlyContinue
"Uninstalled"
