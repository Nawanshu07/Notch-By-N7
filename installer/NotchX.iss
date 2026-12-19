#define Version GetVersionNumbersString("..\.build\UnseenN7.exe")
[Setup]
AppId=NotchX.Desktop
AppName=notch UnseenN7
VersionInfoVersion={#Version}
AppVersion={#Version}
AppPublisher=UnseenN7 contributors
AppSupportURL=https://github.com/Nawanshu07/NotchX/issues
AppUpdatesURL=https://github.com/Nawanshu07/NotchX/releases
DefaultDirName={localappdata}\Programs\UnseenN7
DefaultGroupName=notch UnseenN7
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
SetupIconFile=..\src\NotchX.ico
WizardImageFile=..\.build\welcome.bmp
WizardSmallImageFile=..\.build\icon.bmp
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\UnseenN7.exe
OutputDir=..\dist
OutputBaseFilename=UnseenN7-Setup
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes

[Messages]
WelcomeLabel1=Welcome to notch UnseenN7
WelcomeLabel2=Set up notch UnseenN7 for your Windows account. Quit any running copy from the system tray before continuing.%n%nBased on OpenPixel / NotchPixel Deck, originally created by justnightt (https://github.com/JustNightt/OpenPixel).

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\.build\UnseenN7.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"
Source: "..\assets\fonts\LICENSE.txt"; DestDir: "{app}\assets\fonts"

[Icons]
Name: "{group}\notch UnseenN7"; Filename: "{app}\UnseenN7.exe"
Name: "{userdesktop}\notch UnseenN7"; Filename: "{app}\UnseenN7.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\UnseenN7.exe"; Description: "Launch notch UnseenN7"; Flags: postinstall nowait skipifsilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('Install .NET Framework 4.8 or newer before installing notch UnseenN7.', mbError, MB_OK, IDOK);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and (not WizardSilent) and CheckForMutexes('Local\NotchX.Desktop.v2') then
  begin
    MsgBox('Choose Quit notch UnseenN7 from the system tray, then click Install again.', mbInformation, MB_OK);
    Result := False;
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Command: String;
  Key: String;
begin
  if Step <> usUninstall then Exit;
  Key := 'Software\Microsoft\Windows\CurrentVersion\Run';
  if RegQueryStringValue(HKCU, Key, 'UnseenN7', Command) and
     (CompareText(Command, ExpandConstant('"{app}\UnseenN7.exe"')) = 0) then
    RegDeleteValue(HKCU, Key, 'UnseenN7');
end;
