#define Version GetVersionNumbersString("..\.build\NotchX.exe")
[Setup]
AppId=NotchX.Desktop
AppName=NotchX
VersionInfoVersion={#Version}
AppVersion={#Version}
AppPublisher=NotchX contributors
AppSupportURL=https://github.com/Nawanshu07/NotchX/issues
AppUpdatesURL=https://github.com/Nawanshu07/NotchX/releases
DefaultDirName={localappdata}\Programs\NotchX
DefaultGroupName=NotchX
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
UninstallDisplayIcon={app}\NotchX.exe
OutputDir=..\dist
OutputBaseFilename=NotchX-Setup
LicenseFile=..\LICENSE
Compression=lzma2
SolidCompression=yes

[Messages]
WelcomeLabel1=Welcome to NotchX
WelcomeLabel2=Set up NotchX for your Windows account. Quit any running copy from the system tray before continuing.%n%nBased on OpenPixel / NotchPixel Deck, originally created by justnightt (https://github.com/JustNightt/OpenPixel).

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\.build\NotchX.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"
Source: "..\THIRD_PARTY_NOTICES.md"; DestDir: "{app}"
Source: "..\assets\fonts\LICENSE.txt"; DestDir: "{app}\assets\fonts"

[Icons]
Name: "{group}\NotchX"; Filename: "{app}\NotchX.exe"
Name: "{userdesktop}\NotchX"; Filename: "{app}\NotchX.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\NotchX.exe"; Description: "Launch NotchX"; Flags: postinstall nowait skipifsilent

[Code]
function InitializeSetup(): Boolean;
begin
  Result := IsDotNetInstalled(net48, 0);
  if not Result then
    SuppressibleMsgBox('Install .NET Framework 4.8 or newer before installing NotchX.', mbError, MB_OK, IDOK);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if (CurPageID = wpReady) and (not WizardSilent) and CheckForMutexes('Local\NotchX.Desktop.v2') then
  begin
    MsgBox('Choose Quit NotchX from the system tray, then click Install again.', mbInformation, MB_OK);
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
  if RegQueryStringValue(HKCU, Key, 'NotchX', Command) and
     (CompareText(Command, ExpandConstant('"{app}\NotchX.exe"')) = 0) then
    RegDeleteValue(HKCU, Key, 'NotchX');
end;
