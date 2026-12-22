; WinSweep AI Cleaner installer script for Inno Setup 6.
; Build inputs are produced by scripts\build-release.ps1 into ..\dist.
#define MyAppName "WinSweep AI Cleaner"
#ifndef MyAppVersion
#define MyAppVersion "1.2.3"
#endif
#define MyAppPublisher "WinSweep"
#define MyAppExeName "WinSweep.exe"

[Setup]
AppId={{7C4B0A52-3E1F-4D77-9B52-8F6A1D2C9E30}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\Programs\WinSweep
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\dist
OutputBaseFilename=WinSweep-Setup-{#MyAppVersion}
SetupIconFile=..\src\WinSweep.App\Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; GroupDescription: "Additional icons:"

[Files]
Source: "..\dist\WinSweep.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\dist\rules\*"; DestDir: "{app}\rules"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch {#MyAppName}"; Flags: nowait postinstall skipifsilent

; User data in %LOCALAPPDATA%\WinSweep (rules, backups, logs) is kept on uninstall.
