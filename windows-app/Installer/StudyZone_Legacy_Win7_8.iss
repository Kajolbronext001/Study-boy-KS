; Study Zone — Universal Legacy Windows Installer (Windows 7 SP1 / 8 / 8.1 / 10 / 11)
#define MyAppName "Study Zone"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Kajol Sardar"
#define MyAppExeName "StudyZone.exe"

[Setup]
AppId={{8F2A91B4-6B31-4E57-A0B2-179784558101}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
MinVersion=6.1sp1
OutputDir=..\..\artifacts
OutputBaseFilename=StudyZone_Setup_Win7_8_Legacy
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Files]
Source: "..\..\publish\win7-8-legacy\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Study Zone"; Flags: nowait postinstall skipifsilent
