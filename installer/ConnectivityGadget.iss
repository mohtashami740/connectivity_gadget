; Inno Setup 6 script: per-user installer (no administrator rights).
; Build after "dotnet publish ... -o publish" from the repository root:
;   ISCC.exe /DAppVersion=X.Y.Z installer\ConnectivityGadget.iss
; Output: dist\ConnectivityGadget-vX.Y.Z-win-x64-setup.exe

#ifndef AppVersion
  #error Pass the version: ISCC.exe /DAppVersion=X.Y.Z installer\ConnectivityGadget.iss
#endif

#define AppName "Connectivity Gadget"
#define AppExe  "ConnectivityGadget.exe"
#define RepoUrl "https://github.com/mohtashami740/connectivity_gadget"
; Name of the single-instance mutex created in src/App.xaml.cs.
#define AppMutexName "ConnectivityGadgetSingleInstance"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"

[Setup]
; Never change AppId: upgrades, the uninstaller and winget identify the app by it.
AppId={{7B0C1C52-6E0B-4B7E-9C55-3D0A3F4E8A21}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=mohtashami740
AppPublisherURL={#RepoUrl}
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
VersionInfoVersion={#AppVersion}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
UninstallDisplayName={#AppName}
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\src\app.ico
OutputDir=..\dist
OutputBaseFilename=ConnectivityGadget-v{#AppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
; Close a running gadget when upgrading. Do not use AppMutex here: it makes
; silent installs (winget) abort while the gadget is running.
CloseApplications=force
RestartApplications=no

; The app can change the start at sign-in too (Settings > Start with Windows),
; so the current registry value counts, not the choice of the last installation.
UsePreviousTasks=no

[Tasks]
Name: startup; Description: "Start {#AppName} when I sign in to Windows"; Flags: unchecked; Check: not StartsAtSignIn
Name: keepstartup; Description: "Start {#AppName} when I sign in to Windows"; Check: StartsAtSignIn

[Files]
Source: "..\publish\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[Registry]
Root: HKCU; Subkey: "{#RunKey}"; ValueType: string; ValueName: "ConnectivityGadget"; ValueData: """{app}\{#AppExe}"""; Tasks: startup keepstartup; Flags: uninsdeletevalue
Root: HKCU; Subkey: "{#RunKey}"; ValueType: none; ValueName: "ConnectivityGadget"; Tasks: not (startup or keepstartup); Flags: deletevalue

[Run]
; Interactive install: offer to start the gadget.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent; Check: not IsGadgetRunning
; Silent upgrade: start the gadget again if it was running before.
Filename: "{app}\{#AppExe}"; Flags: nowait; Check: ShouldRestartGadget

[Code]
var
  WasRunning: Boolean;

function IsGadgetRunning: Boolean;
begin
  Result := CheckForMutexes('{#AppMutexName}');
end;

function StartsAtSignIn: Boolean;
begin
  Result := RegValueExists(HKCU, '{#RunKey}', 'ConnectivityGadget');
end;

function InitializeSetup: Boolean;
begin
  WasRunning := IsGadgetRunning;
  Result := True;
end;

function ShouldRestartGadget: Boolean;
begin
  Result := WizardSilent and WasRunning and not IsGadgetRunning;
end;

// The gadget keeps running in the tray, so it has to be ended before its
// file can be removed. Settings in %APPDATA%\ConnectivityGadget are kept.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode, I: Integer;
  Command: String;
begin
  // Also remove a start at sign-in that was turned on in the app.
  if (CurUninstallStep = usUninstall) and
     RegQueryStringValue(HKCU, '{#RunKey}', 'ConnectivityGadget', Command) and
     (CompareText(Command, ExpandConstant('"{app}\{#AppExe}"')) = 0) then
    RegDeleteValue(HKCU, '{#RunKey}', 'ConnectivityGadget');

  if (CurUninstallStep = usUninstall) and IsGadgetRunning then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM {#AppExe}', '',
      SW_HIDE, ewWaitUntilTerminated, ResultCode);
    for I := 1 to 50 do
    begin
      if not IsGadgetRunning then Break;
      Sleep(100);
    end;
    Sleep(300);
  end;
end;
