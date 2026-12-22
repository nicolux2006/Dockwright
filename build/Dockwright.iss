; Installs for the current user, for all users or as a portable copy. Build with build/Build-Release.ps1.
; Defines: Version, Arch (x64 or arm64), Source (published files), Output, optionally Test (separate id and name,
; so the installer can be tested next to a real installation)
#ifdef Test
  #define AppName "Dockwright Test"
  #define Id "{{0F4C1D7E-52B4-4B7E-8F0B-6B1D7C1A9E55}"
#else
  #define AppName "Dockwright"
  ; Also used in src/Dockwright.Agent/Updater.cs.
  #define Id "{{6E0B7C52-3C1F-4C0B-9C55-3B7E5B0D9A41}"
#endif
#define UninstallKey "Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Copy(Id, 2) + "_is1"
[Setup]
AppId={#Id}
AppName={#AppName}
AppVersion={#Version}
AppVerName={#AppName} {#Version}
AppPublisher=Nicolux2006
AppPublisherURL=https://github.com/nicolux2006/Dockwright
AppSupportURL=https://github.com/nicolux2006/Dockwright
AppContact=contact@nicolux2006.at
VersionInfoVersion={#Version}
LicenseFile=..\LICENSE
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=commandline
; Only used to remove settings of the user who uninstalls.
UsedUserAreasWarning=no
Uninstallable=not IsPortable
MinVersion=10.0.19041
#if Arch == "arm64"
ArchitecturesAllowed=arm64
ArchitecturesInstallIn64BitMode=arm64
#else
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#endif
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=no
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
en.ModeTitle=How do you want to use Dockwright?
de.ModeTitle=Wie möchtest du Dockwright verwenden?
en.ModeText=You can change this later by running this installer again.
de.ModeText=Das lässt sich später ändern, indem du dieses Setup noch einmal startest.
en.ModeUser=Install only for me (recommended). No administrator permission needed, updates install by themselves.
de.ModeUser=Nur für mich installieren (empfohlen). Braucht keine Administratorrechte, Updates installieren sich von selbst.
en.ModeAll=Install for all users of this computer. Needs administrator permission, also for each update.
de.ModeAll=Für alle Benutzer dieses Computers installieren. Braucht Administratorrechte, auch bei jedem Update.
en.ModePortable=Portable. Only copies the program into a folder, without start menu entry and uninstaller.
de.ModePortable=Portabel. Kopiert das Programm nur in einen Ordner, ohne Startmenü-Eintrag und Deinstallation.
en.OtherUser=Dockwright is running for another user who is signed in. Please sign that user out and try again.
de.OtherUser=Dockwright läuft noch bei einem anderen angemeldeten Benutzer. Bitte melde diesen Benutzer ab und versuche es noch einmal.
en.ForAllExists=Dockwright is already installed for all users. Please uninstall it first in the Windows settings.
de.ForAllExists=Dockwright ist bereits für alle Benutzer installiert. Bitte deinstalliere es zuerst in den Windows-Einstellungen.
en.StillRunning=Dockwright is still running. Please exit it from its tray icon and try again.
de.StillRunning=Dockwright läuft noch. Bitte beende es über das Symbol neben der Uhr und versuche es noch einmal.
en.DeleteSettings=Do you also want to delete your Dockwright settings and known docks?
de.DeleteSettings=Möchtest du auch deine Dockwright-Einstellungen und bekannten Docks löschen?

[InstallDelete]
Type: filesandordirs; Name: "{app}\Settings"; Check: IsOwnFolder

[Files]
Source: "{#Source}\Dockwright.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\Settings\*"; DestDir: "{app}\Settings"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Dockwright.exe"; Parameters: "--settings"; Check: not IsPortable

[Run]
; Changing from "only for me" to "for all users": removes the old copy, keeps settings and autostart.
Filename: "{app}\Dockwright.exe"; Parameters: "--replace ""{code:OldUninstaller}"""; Check: HasOldCopy; Flags: runhidden runasoriginaluser
; Also after silent updates. The first start opens the setup, which asks about starting with Windows.
; Never with administrator rights, Dockwright would refuse to run.
Filename: "{app}\Dockwright.exe"; Flags: nowait runasoriginaluser

[UninstallRun]
; Exits Dockwright, restores the lid action and removes the autostart entry.
Filename: "{app}\Dockwright.exe"; Parameters: "--uninstall"; Flags: runhidden; RunOnceId: "Release"

[Code]
const
  ModeUser = 0;
  ModeAll = 1;
  ModePortable = 2;
var
  ModePage: TInputOptionWizardPage;
  Restarting: Boolean;

function IsPortable: Boolean;
begin
  if IsAdminInstallMode then Result := False
  else if WizardSilent then Result := ExpandConstant('{param:portable|0}') = '1'
  else Result := (ModePage <> nil) and (ModePage.SelectedValueIndex = ModePortable);
end;

{ A folder chosen by the user may contain something else called "Settings". }
function IsOwnFolder: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\Settings\Dockwright.Settings.exe'));
end;

function InstalledForAll: Boolean;
begin
  Result := RegKeyExists(HKLM, '{#UninstallKey}');
end;

{ Uninstaller of a copy that was installed only for the current user. The first, not elevated Setup
  passes it on, because the administrator may be someone else. }
function OldUninstaller(Param: String): String;
begin
  Result := ExpandConstant('{param:replace|}');
  if (Result = '') and RegQueryStringValue(HKCU, '{#UninstallKey}', 'UninstallString', Result) then
    Result := RemoveQuotes(Result);
end;

function HasOldCopy: Boolean;
begin
  Result := IsAdminInstallMode and (OldUninstaller('') <> '');
end;

procedure InitializeWizard;
begin
  ModePage := CreateInputOptionPage(wpWelcome, CustomMessage('ModeTitle'), CustomMessage('ModeText'), '', True, False);
  ModePage.Add(CustomMessage('ModeUser'));
  ModePage.Add(CustomMessage('ModeAll'));
  ModePage.Add(CustomMessage('ModePortable'));
  if InstalledForAll then ModePage.SelectedValueIndex := ModeAll else ModePage.SelectedValueIndex := ModeUser;
end;

function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := False;
  if PageID = ModePage.ID then Result := IsAdminInstallMode
  { An update stays where the program is. }
  else if PageID = wpSelectDir then Result := not IsPortable and (WizardForm.PrevAppDir <> '');
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var
  Code: Integer;
  Params: String;
begin
  Result := True;
  { Silent: the command line decides, see IsPortable. }
  if (CurPageID <> ModePage.ID) or WizardSilent then exit;
  case ModePage.SelectedValueIndex of
    ModeAll:
      begin
        { Starts over with administrator rights. }
        Params := '/ALLUSERS /LANG=' + ActiveLanguage;
        if OldUninstaller('') <> '' then Params := Params + ' "/REPLACE=' + OldUninstaller('') + '"';
        if ShellExec('', ExpandConstant('{srcexe}'), Params, '', SW_SHOWNORMAL, ewNoWait, Code) then
        begin
          Restarting := True;
          WizardForm.Close;
        end;
        Result := False;
      end;
    ModePortable:
      WizardForm.DirEdit.Text := ExpandConstant('{src}\{#AppName}');
    ModeUser:
      if WizardForm.PrevAppDir <> '' then WizardForm.DirEdit.Text := WizardForm.PrevAppDir
      else WizardForm.DirEdit.Text := ExpandConstant('{autopf}\{#AppName}');
  end;
end;

procedure CancelButtonClick(CurPageID: Integer; var Cancel, Confirm: Boolean);
begin
  if Restarting then Confirm := False;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
  Params: String;
begin
  Result := '';
  if not IsAdminInstallMode and not IsPortable and InstalledForAll then
  begin
    Result := CustomMessage('ForAllExists');
    exit;
  end;
  Params := '--quit';
  if IsAdminInstallMode then Params := '--quit --all-users';
  { The new program knows how to ask any older or portable copy to exit. }
  ExtractTemporaryFile('Dockwright.exe');
  if not Exec(ExpandConstant('{tmp}\Dockwright.exe'), Params, '', SW_HIDE, ewWaitUntilTerminated, Code) then Code := 1;
  case Code of
    0: Sleep(1000); { The settings window closes itself right after. }
    2: Result := CustomMessage('OtherUser');
  else
    Result := CustomMessage('StillRunning');
  end;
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
