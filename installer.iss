; Canonical Windows installer. Publish the release to dist before compiling.
; Output: dist\agPod-Setup.exe. Keep this AppId stable for upgrades.
#define MyAppName "agPod"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Google Antigravity Community"
#define MyAppExeName "AgyPet.exe"
#ifndef MyAppPublishDir
  #define MyAppPublishDir "dist"
#endif

[Setup]
AppId={{5D8C3E92-2309-4C8E-A98B-783E00F067C1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\agPod
DisableDirPage=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename=agPod-Setup
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
SetupIconFile=Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName},0

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startupicon"; Description: "Automatically start with Windows"; GroupDescription: "Startup options:"

[Files]
Source: "{#MyAppPublishDir}\AgyPet.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "THIRD-PARTY-LICENSES"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\Google.Antigravity.Pod"; ValueType: string; ValueName: "DisplayName"; ValueData: "agPod"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\Google.Antigravity.Pod"; ValueType: string; ValueName: "IconUri"; ValueData: """{app}\{#MyAppExeName}"",0"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AgyPet"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startupicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Parameters: "install"; Flags: runhidden
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Revoke Google Calendar access and delete its stored credentials and event cache.
Filename: "{app}\{#MyAppExeName}"; Parameters: "purge-calendar-data"; Flags: runhidden waituntilterminated; RunOnceId: "PurgeCalendarData"
; Delete the Last.fm key, secret and session from Credential Manager.
Filename: "{app}\{#MyAppExeName}"; Parameters: "purge-scrobbler-data"; Flags: runhidden waituntilterminated; RunOnceId: "PurgeScrobblerData"
Filename: "{app}\{#MyAppExeName}"; Parameters: "uninstall"; Flags: runhidden; RunOnceId: "UninstallHooks"
