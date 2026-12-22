; Per-user installer, no administrator rights. Build with build/Build-Release.ps1.
; Defines: Version, Arch (x64 or arm64), Source (published files), Output
[Setup]
AppId={{6E0B7C52-3C1F-4C0B-9C55-3B7E5B0D9A41}
AppName=Dockwright
AppVersion={#Version}
AppVerName=Dockwright {#Version}
AppPublisher=Nicolux2006
AppPublisherURL=https://github.com/nicolux2006/Dockwright
AppSupportURL=https://github.com/nicolux2006/Dockwright
AppContact=contact@nicolux2006.at
VersionInfoVersion={#Version}
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
MinVersion=10.0.19041
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
DefaultDirName={autopf}\Dockwright
DisableProgramGroupPage=yes
DisableDirPage=auto
WizardStyle=modern dynamic
SetupIconFile=..\assets\generated\app.ico
UninstallDisplayIcon={app}\Dockwright.exe
OutputDir={#Output}
OutputBaseFilename=Dockwright-Setup-{#Arch}
Compression=lzma2/max
SolidCompression=yes
; Dockwright is asked to exit below, so that it restores the lid action first. The Restart Manager
; would only end it.
CloseApplications=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.StillRunning=Dockwright is still running. Please exit it from its tray icon and try again.
de.StillRunning=Dockwright läuft noch. Bitte beende es über das Symbol neben der Uhr und versuche es noch einmal.
en.DeleteSettings=Do you also want to delete your Dockwright settings and known docks?
de.DeleteSettings=Möchtest du auch deine Dockwright-Einstellungen und bekannten Docks löschen?

[InstallDelete]
Type: filesandordirs; Name: "{app}\Settings"

[Files]
Source: "{#Source}\Dockwright.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\Settings\*"; DestDir: "{app}\Settings"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Dockwright"; Filename: "{app}\Dockwright.exe"; Parameters: "--settings"

[Run]
; Also after silent updates. The first start opens the setup, which asks about starting with Windows.
Filename: "{app}\Dockwright.exe"; Flags: nowait

[UninstallRun]
; Exits Dockwright, restores the lid action and removes the autostart entry.
Filename: "{app}\Dockwright.exe"; Parameters: "--uninstall"; Flags: runhidden; RunOnceId: "Release"

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  { The new program knows how to ask any older or portable copy to exit. }
  ExtractTemporaryFile('Dockwright.exe');
  if not Exec(ExpandConstant('{tmp}\Dockwright.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) or (Code <> 0) then
    Result := CustomMessage('StillRunning')
  else
    { The settings window closes itself right after. }
    Sleep(1000);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
  if CurUninstallStep <> usPostUninstall then exit;
  Data := ExpandConstant('{localappdata}\Dockwright');
  if not DirExists(Data) then exit;
  DelTree(Data + '\update', True, True, True);
  if not UninstallSilent and (MsgBox(CustomMessage('DeleteSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    DelTree(Data, True, True, True);
end;
