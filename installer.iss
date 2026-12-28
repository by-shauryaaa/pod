; Canonical Windows installer. Publish the release to dist\arm64 or dist\x64 before compiling.
; Keep this AppId stable for upgrades.
#define MyAppName "pod"
#define MyAppVersion "1.0.0-beta"
#define MyAppPublisher "pod"
#define MyAppExeName "AgyPet.exe"
#ifndef MyAppPublishDir
  #define MyAppPublishDir "dist"
#endif
#ifndef MyAppOutputBaseFilename
  #define MyAppOutputBaseFilename "pod-Setup"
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
; Shortcuts from when the app was called agPod.
Type: files; Name: "{autoprograms}\agPod.lnk"
Type: files; Name: "{autodesktop}\agPod.lnk"

[Files]
Source: "{#MyAppPublishDir}\AgyPet.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#MyAppPublishDir}\agPod-hook.exe"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "THIRD-PARTY-LICENSES"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; An unused name from early versions.
Root: HKCU; Subkey: "Software\Classes\AppUserModelId\Google.Antigravity.Pod"; ValueType: none; Flags: deletekey dontcreatekey
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "AgyPet"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startupicon

[Run]
; If the old copy was closed before it could put the music app's volume back, do it now.
Filename: "{app}\{#MyAppExeName}"; Parameters: "restore-volumes"; Flags: runhidden
Filename: "{app}\{#MyAppExeName}"; Parameters: "install"; Flags: runhidden
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Remove stored credentials, settings (config.json, AOD, Pomodoro), caches, logs and startup entry.
Filename: "{app}\{#MyAppExeName}"; Parameters: "purge-all-data"; Flags: runhidden waituntilterminated; RunOnceId: "PurgeAllData"
Filename: "{app}\{#MyAppExeName}"; Parameters: "uninstall"; Flags: runhidden waituntilterminated; RunOnceId: "UninstallHooks"

[Code]
// Volume boost keeps the music app at 1 % in the volume mixer while its louder copy plays. Setting this event makes pod's helper put the
// volume back and exit, which closes the event. See Boost\BoostHelper.cs.
function OpenEventW(Access: DWORD; Inherit: BOOL; Name: String): THandle; external 'OpenEventW@kernel32.dll stdcall setuponly';
function SetEvent(Event: THandle): BOOL; external 'SetEvent@kernel32.dll stdcall setuponly';
function CloseHandle(Handle: THandle): BOOL; external 'CloseHandle@kernel32.dll stdcall setuponly';

procedure StopVolumeBoost();
var
  Event: THandle;
  I: Integer;
begin
  for I := 1 to 30 do
  begin
    Event := OpenEventW(2 { EVENT_MODIFY_STATE }, False, 'Local\agPod_BoostStop');
    if Event = 0 then Exit;
    SetEvent(Event);
    CloseHandle(Event);
    Sleep(100);
  end;
end;

// Windows remembers an app's volume, and only an open app's can be changed. Name the ones that stay turned down.
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ResultCode: Integer;
  Names: AnsiString;
  NamesFile: String;
begin
  if CurUninstallStep <> usUninstall then Exit;
  NamesFile := ExpandConstant('{tmp}\pod-volumes.txt');
  Exec(ExpandConstant('{app}\{#MyAppExeName}'), 'restore-volumes "' + NamesFile + '"', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  if (not UninstallSilent) and LoadStringFromFile(NamesFile, Names) then
    MsgBox('Volume boost turned these apps down, and pod can''t turn them back up because they are closed:' + #13#10#13#10 + UTF8Decode(Names) + #13#10
      + 'If one is very quiet, open it, then go to Settings > System > Sound > Volume mixer and turn it up.', mbInformation, MB_OK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ResultCode: Integer;
begin
  StopVolumeBoost();
  // Stop running instances before file replacement so Prism's XtaCache releases x64 binaries cleanly.
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM AgyPet.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM agPod-hook.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Sleep(300);
  Result := '';
end;
