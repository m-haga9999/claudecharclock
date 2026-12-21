# Builds bin\ClawdClock.exe with the C# compiler that ships with Windows (.NET Framework 4).
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
New-Item -ItemType Directory -Force bin | Out-Null
$common = @('/nologo', '/target:winexe', '/codepage:65001', '/optimize+', '/r:System.Windows.Forms.dll', '/r:System.Drawing.dll', '/r:System.Core.dll')

# 1st pass: build, then let the program draw its own icon
& $csc @common '/out:bin\ClawdClock.exe' ClawdClock.cs
if ($LASTEXITCODE) { throw 'build failed' }
Start-Process -Wait -FilePath "$PSScriptRoot\bin\ClawdClock.exe" -ArgumentList '--make-icon', "`"$PSScriptRoot\clawd.ico`""

# 2nd pass: build again with the icon embedded
& $csc @common '/out:bin\ClawdClock.exe' '/win32icon:clawd.ico' ClawdClock.cs
if ($LASTEXITCODE) { throw 'build failed' }
Get-Item bin\ClawdClock.exe
