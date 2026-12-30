# Builds pod-Setup-<arch>.exe from a clean publish. It never replaces an installer that is already there.
# Needs the .NET 10 SDK, Inno Setup 6 and the dictation engine
# (scripts\Get-DictationEngine.ps1). Run one after the other to build both: they share the obj folder.
param([Parameter(Mandatory)][ValidateSet('arm64', 'x64')][string]$Arch, [string]$To = 'dist')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Push-Location $root
try {
    $setup = "$To\pod-Setup-$Arch.exe"
    if (Test-Path $setup) { throw "$setup already exists. Move it, or choose another folder with -To." }
    # A folder only this script uses, emptied so nothing old gets packed.
    $out = "obj\installer\$Arch"
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    # Pointing at another .NET than the one that runs, these break trimming (error MSB4216).
    if ($env:DOTNET_ROOT -and (Get-Command dotnet).Source -ne (Join-Path $env:DOTNET_ROOT 'dotnet.exe')) { $env:DOTNET_ROOT = $env:MSBuildSDKsPath = $null }
    dotnet publish AgyPet.csproj -c Release -r "win-$Arch" --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o $out --nologo -v q
    if ($LASTEXITCODE) { throw 'Publishing pod failed.' }
    dotnet publish HookCli\HookCli.csproj -c Release -r "win-$Arch" -o $out --nologo -v q
    if ($LASTEXITCODE) { throw 'Publishing the hook failed.' }
    $iscc = (Get-Command ISCC -ErrorAction SilentlyContinue).Source
    foreach ($folder in "$env:LOCALAPPDATA\Programs\Inno Setup 6", "${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6") {
        if (-not $iscc -and (Test-Path "$folder\ISCC.exe")) { $iscc = "$folder\ISCC.exe" }
    }
    if (-not $iscc) { throw 'Inno Setup 6 is missing: https://jrsoftware.org/isinfo.php' }
    # x64os: the x64 installer refuses ARM64, where pod would run slowly under emulation.
    $allowed = if ($Arch -eq 'x64') { 'x64os' } else { 'arm64' }
    & $iscc /Qp "/O$To" "/DMyAppPublishDir=$out" "/DMyAppOutputBaseFilename=pod-Setup-$Arch" "/DMyAppArchAllowed=$allowed" "/DMyAppArchInstall64=$allowed" installer.iss
    if ($LASTEXITCODE) { throw 'Making the installer failed.' }
    Get-Item $setup | ForEach-Object { '{0}  {1:N0} bytes  SHA-256 {2}' -f $_.Name, $_.Length, (Get-FileHash $_.FullName).Hash }
}
finally { Pop-Location }
