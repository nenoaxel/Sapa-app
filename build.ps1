# Builds Sapa.exe into .\out with the C# compiler that ships with Windows (.NET Framework 4.8).
#   .\build.ps1                 -> out\Sapa.exe            (the version people download)
#   .\build.ps1 -Out dir        -> dir\Sapa.exe
#   .\build.ps1 -Test -Out dir  -> test build: adds the preview walk-throughs and test switches
param([string]$Out = (Join-Path $PSScriptRoot 'out'), [switch]$Test)
$src = Join-Path $PSScriptRoot 'src'
New-Item -ItemType Directory -Force $Out | Out-Null
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wm = "$env:WINDIR\System32\WinMetadata"
$files = Get-ChildItem $src -Filter *.cs | Where-Object { $Test -or $_.Name -ne 'Preview.cs' } | ForEach-Object { $_.FullName }
$define = if ($Test) { '/define:SAPA_TEST' } else { '/define:SAPA_RELEASE' }
$refs = 'PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll', 'System.Xaml.dll', 'System.Windows.Forms.dll',
        'System.Drawing.dll', 'System.Web.Extensions.dll', 'System.Device.dll', 'System.Core.dll', 'System.dll', 'System.Xml.dll',
        'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll' |
        ForEach-Object { "/r:$_" }
$refs += "/r:$fw\System.Runtime.dll", "/r:$wm\Windows.Foundation.winmd", "/r:$wm\Windows.Media.winmd", "/r:$wm\Windows.Storage.winmd"
$res = Get-ChildItem $src -Filter *.xaml | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /nowarn:4014,0168,0219 $define "/lib:$fw\WPF" "/out:$Out\Sapa.exe" `
    "/win32icon:$(Join-Path $src 'Sapa.ico')" @res @refs @files
exit $LASTEXITCODE
