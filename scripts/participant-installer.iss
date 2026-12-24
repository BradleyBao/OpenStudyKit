#define AppName "OpenStudyKit Participant"
#define AppExe "Participant.exe"
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#define StartupName "org.openstudykit.participant"

[Setup]
AppId=org.openstudykit.participant
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=OpenStudyKit
DefaultDirName={localappdata}\Programs\OpenStudyKit\Participant
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=OpenStudyKit-participant-{#AppVersion}-win-x64-setup
SetupIconFile=..\Participant\Assets\openstudykit-participant.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/fast
SolidCompression=yes
AppMutex={code:ParticipantMutex}
SetupMutex=OpenStudyKit.Participant.Setup
CloseApplications=no

[Messages]
SetupAppRunningError=Participant is running. Choose Quit Participant from the system tray, then click OK to continue or Cancel to exit Setup.
UninstallAppRunningError=Participant is running. Choose Quit Participant from the system tray, then click OK to continue or Cancel to exit Uninstall.

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Parameters: "--refresh-startup"; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "--refresh-startup"; WorkingDir: "{app}"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent

[Code]
function ParticipantMutex(Param: String): String;
var
  DataDirectory: String;
begin
  { Match the existing single-instance mutex, including for portable copies. }
  DataDirectory := ExpandConstant('{localappdata}\OpenStudyKit\Participant');
  Result := 'OpenStudyKit.Participant.' + UpperCase(GetSHA256OfString(Utf8Encode(DataDirectory)));
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes(ParticipantMutex('')) then
    Result := 'Choose Quit Participant from the system tray before installing.';
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RegisteredCommand: String;
  InstalledCommand: String;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    InstalledCommand := ExpandConstant('"{app}\{#AppExe}" "--sign-in"');
    if RegQueryStringValue(HKCU, '{#RunKey}', '{#StartupName}', RegisteredCommand) and
       SameText(RegisteredCommand, InstalledCommand) then
      RegDeleteValue(HKCU, '{#RunKey}', '{#StartupName}');
  end;
end;
