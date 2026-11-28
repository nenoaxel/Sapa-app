# Test: install with Sapa-Setup.exe, check, uninstall, check, then reinstall with the user's data restored.
# Writes its findings to out\setup-test.txt. Run outside any sandbox.
$ErrorActionPreference = 'Continue'
$root = Split-Path $PSScriptRoot -Parent
$setup = Get-ChildItem (Join-Path $root 'out\Sapa-Setup-*.exe') | Select-Object -First 1
$report = Join-Path $root 'out\setup-test.txt'
$data = Join-Path $env:LOCALAPPDATA 'Sapa'
$app = Join-Path $env:LOCALAPPDATA 'Programs\Sapa'
$backup = Join-Path $env:USERPROFILE 'Downloads\sapa-data-backup'
$uninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\{DBBF05E5-2E3F-49CC-BF8F-735D2F4B034D}_is1'
$ownKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Sapa'
$lnk = Join-Path ([Environment]::GetFolderPath('Programs')) 'Sapa.lnk'
"Sapa setup round-trip test  $(Get-Date -Format s)" | Set-Content $report

function Note($t) { $t | Add-Content $report; Write-Host $t }
function State($label) {
    $task = Get-ScheduledTask -TaskName 'Sapa' -ErrorAction SilentlyContinue
    $procs = @(Get-CimInstance Win32_Process -Filter "Name='Sapa.exe'")
    Note "--- $label"
    Note ("program folder: " + (Test-Path (Join-Path $app 'Sapa.exe')) + "   uninstaller: " + (Test-Path (Join-Path $app 'unins000.exe')))
    Note ("startup task: " + ($(if ($task) { "$($task.State) -> " + $task.Actions[0].Execute } else { 'none' })))
    Note ("running: " + $procs.Count + "  " + (($procs | ForEach-Object { $_.CommandLine }) -join ' | '))
    Note ("Apps entry (installer): " + (Test-Path $uninstKey) + "   Apps entry (Sapa's own): " + (Test-Path $ownKey))
    if (Test-Path $uninstKey) { $k = Get-ItemProperty $uninstKey; Note ("  shown as: " + $k.DisplayName + " " + $k.DisplayVersion + ", by " + $k.Publisher) }
    Note ("Start menu shortcut: " + (Test-Path $lnk) + "   data folder: " + (Test-Path $data))
}

# 0. keep the user's data safe
Remove-Item -Recurse -Force $backup -ErrorAction SilentlyContinue
if (Test-Path $data) { Copy-Item $data $backup -Recurse -Force; Note "backed up data folder to $backup" }
$oldWhisper = Join-Path $env:USERPROFILE 'Sapa\whisper'

# 1. install
Start-Process $setup.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
Start-Sleep 10
State 'after install'
$ev = Join-Path $data 'logs\events.log'
if (Test-Path $ev) { Note ("last events: " + ((Get-Content $ev | Select-Object -Last 3) -join ' | ')) }

# 2. uninstall
Start-Process (Join-Path $app 'unins000.exe') -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
Start-Sleep 5
State 'after uninstall'

# 3. put the user's data back (plus the lyrics engine from the old install folder), then reinstall
if (Test-Path $backup) { Copy-Item $backup $data -Recurse -Force; Note "restored data folder" }
if ((Test-Path $oldWhisper) -and -not (Test-Path (Join-Path $data 'whisper'))) { Copy-Item $oldWhisper (Join-Path $data 'whisper') -Recurse -Force; Note "moved lyrics engine into the data folder" }
Start-Process $setup.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
Start-Sleep 10
State 'after reinstall'
if (Test-Path $ev) { Note ("last events: " + ((Get-Content $ev | Select-Object -Last 2) -join ' | ')) }
Note "DONE"
