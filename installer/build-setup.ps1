# Builds Sapa.exe, then out\Sapa-Setup-<version>.exe with Inno Setup 6.
$root = Split-Path $PSScriptRoot -Parent
& (Join-Path $root 'build.ps1')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$version = (Select-String -Path (Join-Path $root 'src\AppInfo.cs') -Pattern 'Version = "([^"]+)"').Matches[0].Groups[1].Value
$iscc = Get-ChildItem 'C:\Program Files*\Inno Setup 6\ISCC.exe', "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $iscc) { Write-Error 'Inno Setup 6 is not installed (winget install JRSoftware.InnoSetup).'; exit 1 }
& $iscc.FullName /Q "/DAppVersion=$version" (Join-Path $PSScriptRoot 'Sapa.iss')
exit $LASTEXITCODE
