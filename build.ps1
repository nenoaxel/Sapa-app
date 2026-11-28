# Builds Sapa.exe into .\out with the C# compiler that ships with Windows (.NET Framework 4.8).
#   .\build.ps1            -> out\Sapa.exe
#   .\build.ps1 -Out dir   -> dir\Sapa.exe
param([string]$Out = (Join-Path $PSScriptRoot 'out'))
$src = Join-Path $PSScriptRoot 'src'
New-Item -ItemType Directory -Force $Out | Out-Null
$fw = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wm = "$env:WINDIR\System32\WinMetadata"
$files = Get-ChildItem $src -Filter *.cs | ForEach-Object { $_.FullName }
$refs = 'PresentationFramework.dll', 'PresentationCore.dll', 'WindowsBase.dll', 'System.Xaml.dll', 'System.Windows.Forms.dll',
        'System.Drawing.dll', 'System.Web.Extensions.dll', 'System.Device.dll', 'System.Core.dll', 'System.dll', 'System.Xml.dll' |
        ForEach-Object { "/r:$_" }
$refs += "/r:$fw\System.Runtime.dll", "/r:$wm\Windows.Foundation.winmd", "/r:$wm\Windows.Media.winmd", "/r:$wm\Windows.Storage.winmd"
& "$fw\csc.exe" /nologo /target:winexe /optimize+ /platform:anycpu /nowarn:4014,0168,0219 "/lib:$fw\WPF" "/out:$Out\Sapa.exe" `
    "/win32icon:$(Join-Path $src 'Sapa.ico')" "/resource:$src\island.xaml,island.xaml" "/resource:$src\settings.xaml,settings.xaml" `
    @refs @files
exit $LASTEXITCODE
