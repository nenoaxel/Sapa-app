; Sapa-Setup.exe (Inno Setup 6). Build: .\installer\build-setup.ps1
; Per-user install, no administrator rights needed.

#define AppName "Sapa"
#ifndef AppVersion
  #define AppVersion "0.9.0"
#endif

[Setup]
; never change AppId: it's how Windows recognises updates of the same app
AppId={{DBBF05E5-2E3F-49CC-BF8F-735D2F4B034D}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=nenoaxel
AppComments=A little helper at the top of your screen
DefaultDirName={localappdata}\Programs\{#AppName}
DisableDirPage=auto
DisableProgramGroupPage=yes
DisableReadyPage=yes
PrivilegesRequired=lowest
OutputDir=..\out
OutputBaseFilename=Sapa-Setup-{#AppVersion}
SetupIconFile=..\src\Sapa.ico
UninstallDisplayIcon={app}\Sapa.exe
UninstallDisplayName={#AppName}
WizardStyle=modern
Compression=lzma2/max
SolidCompression=yes
MinVersion=10.0
ArchitecturesAllowed=x64compatible arm64
LicenseFile=..\LICENSE
InfoBeforeFile=privacy.txt
CloseApplications=no

[Files]
Source: "..\out\Sapa.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\Sapa.exe"; Comment: "A little helper at the top of your screen"

[Run]
; sets up the "Sapa" startup task and starts it (the welcome screen appears on first run)
Filename: "{app}\Sapa.exe"; Parameters: "--install"; StatusMsg: "Starting Sapa..."; Flags: runhidden waituntilterminated

[UninstallRun]
; stops Sapa, removes its startup task, restores the accent colour and deletes its data folder
Filename: "{app}\Sapa.exe"; Parameters: "--uninstall"; RunOnceId: "SapaCleanup"; Flags: runhidden waituntilterminated

[Code]
// a running copy holds Sapa.exe open: stop it (and its keeper) before files are replaced
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM Sapa.exe', '', SW_HIDE, ewWaitUntilTerminated, Code);
  Sleep(500);
  Result := '';
end;
