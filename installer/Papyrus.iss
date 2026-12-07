; Papyrus - Inno Setup 6 script
; Build with installer\build-installer.ps1 (publishes the app first), or manually:
;   dotnet publish src\Papyrus.App -c Release -r win-x64 --self-contained true -o publish\win-x64
;   ISCC installer\Papyrus.iss

#define MyAppName       "Papyrus"
#define MyAppExeName    "Papyrus.exe"
#define MyAppPublisher  "Yohan"
#define PublishDir      AddBackslash(SourcePath) + "..\publish\win-x64"

#if !FileExists(PublishDir + "\" + MyAppExeName)
  #error "Papyrus.exe not found in publish\win-x64. Run build-installer.ps1 (or dotnet publish) first."
#endif

; Version comes from the published exe (<Version> in Papyrus.App.csproj)
#define MyAppVersion    GetVersionNumbersString(PublishDir + "\" + MyAppExeName)

[Setup]
; Never change AppId: it is how upgrades and uninstall find the existing installation.
AppId={{8A4F88E9-6332-44B3-9E40-F8473EAAA10E}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; Per-machine by default; the user can choose a per-user install (no admin rights) in the first dialog.
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts\installer
OutputBaseFilename={#MyAppName}-Setup-{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
; Upgrading while the app is open: offer to close it, then restart it afterwards.
CloseApplications=yes
RestartApplications=yes
VersionInfoVersion={#MyAppVersion}
VersionInfoProductName={#MyAppName}
SetupIconFile=..\src\Papyrus.App\Assets\papyrus.ico

[Languages]
Name: "french";  MessagesFile: "compiler:Languages\French.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}";  Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

; Note: settings.json in %AppData%\Papyrus is user data and is kept on uninstall.
