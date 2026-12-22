#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif

[Setup]
AppId={{7E7C60CB-5C07-42E8-9AA2-B7785F08CFC1}
AppName=Agent Desk
AppVersion={#AppVersion}
AppPublisher=Cosmin Toncean
DefaultDirName={localappdata}\Programs\AgentDesk
DefaultGroupName=Agent Desk
DisableProgramGroupPage=yes
; Updates replace the program in this folder, so it is not a choice.
DisableDirPage=yes
PrivilegesRequired=lowest
ArchitecturesInstallIn64BitMode=x64
OutputDir=..\dist
OutputBaseFilename=AgentDesk-Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
SetupIconFile=..\Assets\AgentDesk.ico
VersionInfoVersion={#AppVersion}
UninstallDisplayName=Agent Desk
UninstallDisplayIcon={app}\AgentDesk.exe
SetupLogging=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional shortcuts:"; Flags: unchecked

[Files]
Source: "..\dist\payload\AgentDesk.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Agent Desk"; Filename: "{app}\AgentDesk.exe"; WorkingDir: "{app}"
Name: "{autodesktop}\Agent Desk"; Filename: "{app}\AgentDesk.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\AgentDesk.exe"; Description: "Launch Agent Desk"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Takes Agent Desk's hooks out of the agents' own settings.
Filename: "{app}\AgentDesk.exe"; Parameters: "--disconnect"; Flags: runhidden waituntilterminated; RunOnceId: "Disconnect"

[UninstallDelete]
Type: filesandordirs; Name: "{localappdata}\AgentDesk"

[Code]
// The office hides instead of closing when Windows asks it to, so it is ended here.
procedure CloseOffice;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/IM AgentDesk.exe /F', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(500);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  CloseOffice;
  Result := '';
end;

function InitializeUninstall: Boolean;
begin
  CloseOffice;
  Result := True;
end;
