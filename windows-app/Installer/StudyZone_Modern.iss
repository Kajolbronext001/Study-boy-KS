; Study Zone v2.0 — Professional Windows 10 / 11 / Future x64 Installer (Inno Setup 6)
#define MyAppName "Study Zone"
#define MyAppVersion "2.3.0"
#define MyAppPublisher "Kajol Sardar"
#define MyAppExeName "StudyZone.exe"

[Setup]
AppId={{8F2A91B4-6B31-4E57-A0B2-179784558200}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://www.facebook.com/kajol.bro100
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
ChangesAssociations=yes
; Windows 10 (1809+) / Windows 11 / future Windows 64-bit
MinVersion=10.0.17763
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=..\Assets\StudyZone.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=..\..\artifacts
OutputBaseFilename=StudyZone_Setup_Win10_11_x64
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes

[Files]
Source: "..\..\publish\win10-11-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "assoc_books"; Description: "Register 'Open with Study Zone' for PDF, EPUB, CBZ, and FB2 books"; GroupDescription: "File Associations:"; Flags: unchecked

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKA; Subkey: "Software\Classes\.pdf\OpenWithProgids"; ValueType: string; ValueName: "StudyZone.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assoc_books
Root: HKA; Subkey: "Software\Classes\.epub\OpenWithProgids"; ValueType: string; ValueName: "StudyZone.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assoc_books
Root: HKA; Subkey: "Software\Classes\.cbz\OpenWithProgids"; ValueType: string; ValueName: "StudyZone.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assoc_books
Root: HKA; Subkey: "Software\Classes\.fb2\OpenWithProgids"; ValueType: string; ValueName: "StudyZone.Document"; ValueData: ""; Flags: uninsdeletevalue; Tasks: assoc_books
Root: HKA; Subkey: "Software\Classes\StudyZone.Document"; ValueType: string; ValueName: ""; ValueData: "Study Zone Book Document"; Flags: uninsdeletekey; Tasks: assoc_books
Root: HKA; Subkey: "Software\Classes\StudyZone.Document\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"; Tasks: assoc_books
Root: HKA; Subkey: "Software\Classes\StudyZone.Document\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: assoc_books

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "Launch Study Zone"; Flags: nowait postinstall skipifsilent
