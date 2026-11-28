<#
  Removes Sapa: stops it, removes its startup task, Start menu shortcut and Apps entry, puts the
  Windows accent colour back if Sapa changed it, and deletes its program and data folders.
  Your own lyrics files (Documents\Lyrics) and anything on the Shelf are left alone.
  Run from Settings > Apps > Installed apps > Sapa > Uninstall.
#>

$inst = $PSScriptRoot
$data = Join-Path $env:LOCALAPPDATA 'Sapa'

# stop the keeper first so it can't relaunch the notch
Unregister-ScheduledTask -TaskName 'Sapa' -Confirm:$false -ErrorAction SilentlyContinue
Get-Process -Name 'Sapa' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

# restore the accent colour saved before Sapa first changed it
$backup = Join-Path $data 'accent-backup.json'
if (Test-Path $backup) {
    try {
        $b   = Get-Content $backup -Raw | ConvertFrom-Json
        $dwm = 'HKCU:\Software\Microsoft\Windows\DWM'
        $exp = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent'
        if ($null -ne $b.AccentColor)       { Set-ItemProperty $dwm AccentColor ([int]$b.AccentColor) -Type DWord }
        if ($null -ne $b.ColorizationColor) { Set-ItemProperty $dwm ColorizationColor ([int]$b.ColorizationColor) -Type DWord }
        if ($null -ne $b.AccentColorMenu)   { Set-ItemProperty $exp AccentColorMenu ([int]$b.AccentColorMenu) -Type DWord }
        if ($null -ne $b.StartColorMenu)    { Set-ItemProperty $exp StartColorMenu ([int]$b.StartColorMenu) -Type DWord }
        if ($b.AccentPalette)               { Set-ItemProperty $exp AccentPalette ([Convert]::FromBase64String($b.AccentPalette)) -Type Binary }
        Add-Type @"
using System; using System.Runtime.InteropServices;
public static class SapaUninstallShell {
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, string l, uint flags, uint timeout, out IntPtr res);
    public static void Broadcast() { IntPtr r; SendMessageTimeout((IntPtr)0xffff, 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 300, out r); }
}
"@
        [SapaUninstallShell]::Broadcast()
    } catch {}
}

Remove-Item ([Environment]::GetFolderPath('Programs') + '\Sapa.lnk') -Force -ErrorAction SilentlyContinue
Remove-Item 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Sapa' -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item $data -Recurse -Force -ErrorAction SilentlyContinue

# this script lives in the install folder, so remove the folder after it exits
Start-Process cmd.exe -ArgumentList "/c timeout /t 2 /nobreak >nul & rmdir /s /q `"$inst`"" -WindowStyle Hidden
