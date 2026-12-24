#define AppName "OpenStudyKit " + AppProject
#define AppExe AppProject + ".exe"
#if AppProject == "Participant"
#define AppComponent "participant"
#define CloseMessage "Choose Quit Participant from the system tray before continuing."
#define RunKey "Software\Microsoft\Windows\CurrentVersion\Run"
#define StartupName "org.openstudykit.participant"
#define AppParameters "--refresh-startup"
#else
#define AppComponent "studio"
#define CloseMessage "Close all Studio windows before continuing."
#define AppParameters ""
#endif

[Setup]
AppId=org.openstudykit.{#AppComponent}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=OpenStudyKit
DefaultDirName={localappdata}\Programs\OpenStudyKit\{#AppProject}
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
OutputBaseFilename=OpenStudyKit-{#AppComponent}-{#AppVersion}-win-x64-setup
SetupIconFile=..\{#AppProject}\Assets\openstudykit-{#AppComponent}.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2/fast
SolidCompression=yes
AppMutex={code:AppMutexName}
SetupMutex=OpenStudyKit.{#AppProject}.Setup
CloseApplications=no

[Messages]
SetupAppRunningError={#AppProject} is running. {#CloseMessage} Then click OK to retry or Cancel to exit Setup.
UninstallAppRunningError={#AppProject} is running. {#CloseMessage} Then click OK to retry or Cancel to exit Uninstall.

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Parameters: "{#AppParameters}"; WorkingDir: "{app}"

[Run]
Filename: "{app}\{#AppExe}"; Parameters: "{#AppParameters}"; WorkingDir: "{app}"; Description: "Open {#AppName}"; Flags: nowait postinstall skipifsilent

[Code]
function AppMutexName(Param: String): String;
#if AppProject == "Participant"
var
  DataDirectory: String;
begin
  { Match the existing single-instance mutex, including for portable copies. }
  DataDirectory := ExpandConstant('{localappdata}\OpenStudyKit\Participant');
  Result := 'OpenStudyKit.Participant.' + UpperCase(GetSHA256OfString(Utf8Encode(DataDirectory)));
end;
#else
begin
  Result := 'OpenStudyKit.Studio';
end;
#endif

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if CheckForMutexes(AppMutexName('')) then
    Result := '{#CloseMessage}';
end;

#if AppProject == "Participant"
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
#endif
