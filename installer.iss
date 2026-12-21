; Canonical Windows installer. Publish the release to dist\arm64 or dist\x64 before compiling.
; Keep this AppId stable for upgrades.
#define MyAppName "agPod"
#define MyAppVersion "0.9.1"
#define MyAppPublisher "Google Antigravity Community"
#define MyAppExeName "AgyPet.exe"
#ifndef MyAppPublishDir
  #define MyAppPublishDir "dist"
#endif
#ifndef MyAppOutputBaseFilename
  #define MyAppOutputBaseFilename "agPod-Setup"
#endif
#ifndef MyAppArchAllowed
  #define MyAppArchAllowed "x64compatible arm64"
#endif
#ifndef MyAppArchInstall64
  #define MyAppArchInstall64 "x64compatible arm64"
#endif

[Setup]
AppId={{5D8C3E92-2309-4C8E-A98B-783E00F067C1}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={localappdata}\agPod
; Always the per-user folder: only this user, SYSTEM and Administrators can write there. A folder picked
; elsewhere (such as C:\agPod) would let any user on the PC replace agPod.exe, which then runs as you.
DisableDirPage=yes
UsePreviousAppDir=no
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=dist
OutputBaseFilename={#MyAppOutputBaseFilename}
ArchitecturesAllowed={#MyAppArchAllowed}
ArchitecturesInstallIn64BitMode={#MyAppArchInstall64}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
SetupIconFile=Assets\app.ico
UninstallDisplayIcon={app}\{#MyAppExeName},0

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startupicon"; Description: "Automatically start with Windows"; GroupDescription: "Startup options:"

[InstallDelete]
; Remove stale loose x64 runtime/loader files from older non-single-file installs so ARM64 never probes them.
Type: files; Name: "{app}\wpfgfx_cor3.dll"
Type: files; Name: "{app}\PresentationNative_cor3.dll"
Type: files; Name: "{app}\PenImc_cor3.dll"
Type: files; Name: "{app}\D3DCompiler_47_cor3.dll"
Type: files; Name: "{app}\vcruntime140_cor3.dll"
Type: files; Name: "{app}\AgyPet.deps.json"
Type: files; Name: "{app}\AgyPet.runtimeconfig.json"

[Files]
Source: "{#MyAppPublishDir}\AgyPet.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyAppPublishDir}\agPod-hook.exe"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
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

[Code]
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  // Stop running instances before file replacement so Prism's XtaCache releases x64 binaries cleanly.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM AgyPet.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM agPod-hook.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(300);
  Result := '';
end;
