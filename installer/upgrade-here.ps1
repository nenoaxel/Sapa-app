# Upgrades this PC's Sapa with the newest out\Sapa-Setup-*.exe (silent) and shows that it's running.
$root = Split-Path $PSScriptRoot -Parent
$setup = Get-ChildItem (Join-Path $root 'out\Sapa-Setup-*.exe') | Sort-Object LastWriteTime -Descending | Select-Object -First 1
Write-Host "Installing $($setup.Name)..."
Start-Process $setup.FullName -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait
Start-Sleep 8
Get-CimInstance Win32_Process -Filter "Name='Sapa.exe'" | Select-Object ProcessId, CommandLine | Format-Table -AutoSize | Out-String -Width 200
Get-ChildItem (Join-Path $env:LOCALAPPDATA 'Programs\Sapa') | Select-Object -ExpandProperty Name
Get-Content (Join-Path $env:LOCALAPPDATA 'Sapa\logs\events.log') -Tail 2
