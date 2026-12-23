; Installs for the current user, without administrator rights. Build with build/Build-Release.ps1.
; Both ids are also used in src/Latchwright.Agent/Updater.cs.
; Defines: Version, Arch (x64 or arm64), Source (published files), Output, optionally Test (separate id and name,
; so the installer can be tested next to a real installation)
#ifdef Test
  #define AppName "Latchwright Test"
  #define Id "{{348CA62E-E8DC-49B0-B64E-2935D1E9452A}"
#else
  #define AppName "Latchwright"
  #define Id "{{56707663-8DC0-4C0A-B5C4-E95B2AE1D6F1}"
#endif
[Setup]
AppId={#Id}
AppName={#AppName}
AppVersion={#Version}
AppVerName={#AppName} {#Version}
AppPublisher=Nicolux2006
AppPublisherURL=https://github.com/nicolux2006/Latchwright
AppSupportURL=https://github.com/nicolux2006/Latchwright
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
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=no
WizardStyle=modern dynamic
SetupIconFile=..\assets\generated\app.ico
UninstallDisplayIcon={app}\Latchwright.exe
OutputDir={#Output}
OutputBaseFilename=Latchwright-Setup-{#Arch}
#ifdef Fast
Compression=lzma2/fast
#else
Compression=lzma2/max
#endif
SolidCompression=yes
; Latchwright is asked to exit below; the Restart Manager would only end it.
CloseApplications=no
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[CustomMessages]
en.StillRunning=Latchwright is still running. Please exit it from its tray icon and try again.
de.StillRunning=Latchwright läuft noch. Bitte beende es über das Symbol neben der Uhr und versuche es noch einmal.
en.DeleteSettings=Do you also want to delete your Latchwright settings?
de.DeleteSettings=Möchtest du auch deine Latchwright-Einstellungen löschen?

[InstallDelete]
Type: filesandordirs; Name: "{app}\Settings"; Check: IsOwnFolder

[Files]
Source: "{#Source}\Latchwright.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#Source}\Settings\*"; DestDir: "{app}\Settings"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\Latchwright.exe"

[Run]
; The first start opens the setup. During an update the updater starts the new version itself.
Filename: "{app}\Latchwright.exe"; Check: MayStart; Flags: nowait

[UninstallRun]
; Exits Latchwright and removes the autostart entry.
Filename: "{app}\Latchwright.exe"; Parameters: "--uninstall"; Flags: runhidden; RunOnceId: "Release"

[Code]
function MayStart: Boolean;
begin
  Result := ExpandConstant('{param:nostart|0}') <> '1';
end;

{ A folder chosen by the user may contain something else called "Settings". }
function IsOwnFolder: Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\Settings\Latchwright.Settings.exe'));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Code: Integer;
begin
  Result := '';
  { The new program knows how to ask any older or portable copy to exit. }
  ExtractTemporaryFile('Latchwright.exe');
  if Exec(ExpandConstant('{tmp}\Latchwright.exe'), '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then
    Sleep(1000) { The settings window closes itself right after. }
  else
    Result := CustomMessage('StillRunning');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Data: String;
begin
#ifdef Test
  exit; { Would delete the settings of the real copy. }
#endif
  if CurUninstallStep <> usPostUninstall then exit;
  Data := ExpandConstant('{localappdata}\Latchwright');
  if not DirExists(Data) then exit;
  DelTree(Data + '\update', True, True, True);
  if not UninstallSilent and (MsgBox(CustomMessage('DeleteSettings'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
    DelTree(Data, True, True, True);
end;
