<#
  Installs Sapa for the current user (no admin rights needed) and starts it.
    .\Install.ps1                      -> %LOCALAPPDATA%\Programs\Sapa
    .\Install.ps1 -Dir D:\Apps\Sapa    -> somewhere else
  Expects Sapa.exe and Uninstall.ps1 next to this script (and optionally a whisper\ folder for
  lyrics Auto-sync). Sapa then sets up its own startup task, Start menu shortcut and Apps entry.
#>
param([string]$Dir = (Join-Path $env:LOCALAPPDATA 'Programs\Sapa'))

$here = $PSScriptRoot
if (-not (Test-Path (Join-Path $here 'Sapa.exe'))) { Write-Error "Sapa.exe wasn't found next to this script."; exit 1 }

# stop a running copy so its files can be replaced
Get-Process -Name 'Sapa' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
Start-Sleep -Milliseconds 500

New-Item -ItemType Directory -Force $Dir | Out-Null
Copy-Item (Join-Path $here 'Sapa.exe'), (Join-Path $here 'Uninstall.ps1') $Dir -Force
if (Test-Path (Join-Path $here 'whisper')) { Copy-Item (Join-Path $here 'whisper') $Dir -Recurse -Force }

# registers the "Sapa" startup task and starts it
& (Join-Path $Dir 'Sapa.exe') --install | Out-Null
Write-Host "Sapa is installed in $Dir"
