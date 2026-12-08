param(
    [switch]$Uninstall
)

$ErrorActionPreference = "Stop"
$installDir = "$env:LOCALAPPDATA\AgyPet"
$aumidPath = "HKCU:\Software\Classes\AppUserModelId\Google.Antigravity.Pod"

if ($Uninstall) {
    Write-Host "Uninstalling Antigravity Pet..." -ForegroundColor Yellow
    Get-Process -Name "AgyPet" -ErrorAction SilentlyContinue | ForEach-Object { Stop-Process -Id $_.Id -Force }
    
    if (Test-Path "$installDir\AgyPet.exe") {
        Start-Process -FilePath "$installDir\AgyPet.exe" -ArgumentList 'uninstall' -WindowStyle Hidden -Wait -ErrorAction SilentlyContinue
    }
    
    Remove-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "AgyPet" -ErrorAction SilentlyContinue
    Remove-Item -Path $aumidPath -Recurse -Force -ErrorAction SilentlyContinue
    
    $desktop = [Environment]::GetFolderPath("Desktop")
    $startMenu = [Environment]::GetFolderPath("Programs")
    Remove-Item -Path "$desktop\Antigravity Pet.lnk" -Force -ErrorAction SilentlyContinue
    Remove-Item -Path "$startMenu\Antigravity Pet.lnk" -Force -ErrorAction SilentlyContinue
    
    Write-Host "✅ Uninstallation complete!" -ForegroundColor Green
    return
}

# Stop any running instances before replacing files
Get-Process -Name "AgyPet" -ErrorAction SilentlyContinue | ForEach-Object {
    Stop-Process -Id $_.Id -Force
}
Start-Sleep -Milliseconds 300

$exeSource = "$PSScriptRoot\obj\installer-publish\AgyPet.exe"
if (-not (Test-Path $exeSource)) { $exeSource = "$PSScriptRoot\AgyPet.exe" }

Write-Host "Installing Antigravity Pet to: $installDir..." -ForegroundColor Cyan
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item -Path $exeSource -Destination "$installDir\AgyPet.exe" -Force
$hookSource = Join-Path (Split-Path $exeSource -Parent) "agPod-hook.exe"
if (Test-Path $hookSource) { Copy-Item -Path $hookSource -Destination "$installDir\agPod-hook.exe" -Force }

# Register per-user AppUserModelID for Windows toast notifications
New-Item -Path $aumidPath -Force | Out-Null
Set-ItemProperty -Path $aumidPath -Name "DisplayName" -Value "agPod"
Set-ItemProperty -Path $aumidPath -Name "IconUri" -Value "$installDir\AgyPet.exe,0"

# Create Desktop Shortcut
$wsh = New-Object -ComObject WScript.Shell
$desktop = [Environment]::GetFolderPath("Desktop")
$shortcut = $wsh.CreateShortcut("$desktop\agPod.lnk")
$shortcut.TargetPath = "$installDir\AgyPet.exe"
$shortcut.Description = "agPod Desktop Companion"
$shortcut.Save()

# Create Start Menu Shortcut
$startMenu = [Environment]::GetFolderPath("Programs")
$smShortcut = $wsh.CreateShortcut("$startMenu\agPod.lnk")
$smShortcut.TargetPath = "$installDir\AgyPet.exe"
$smShortcut.Description = "agPod Desktop Companion"
$smShortcut.Save()

# Register Startup (Start with Windows)
Set-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "AgyPet" -Value "$installDir\AgyPet.exe"

# The application owns the lifecycle-only schema and preserves unrelated hooks.
$hookRegistration = Start-Process -FilePath "$installDir\AgyPet.exe" -ArgumentList 'install' -WindowStyle Hidden -Wait -PassThru
if ($hookRegistration.ExitCode -ne 0) { throw 'Failed to register Antigravity lifecycle hooks' }

Write-Host "✅ Installation complete!" -ForegroundColor Green
Write-Host "Launching Antigravity Pet..." -ForegroundColor Yellow
Start-Process -FilePath "$installDir\AgyPet.exe" -WindowStyle Hidden
