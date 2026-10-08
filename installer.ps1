$ErrorActionPreference = "Stop"
$installDir = "$env:LOCALAPPDATA\AgyPet"
$exeSource = "$PSScriptRoot\dist\AgyPet.exe"

if (-not (Test-Path $exeSource)) {
    $exeSource = "$PSScriptRoot\AgyPet.exe"
}

Write-Host "Installing Antigravity Pet to: $installDir..." -ForegroundColor Cyan
New-Item -ItemType Directory -Path $installDir -Force | Out-Null
Copy-Item -Path $exeSource -Destination "$installDir\AgyPet.exe" -Force

# Create Desktop Shortcut
$wsh = New-Object -ComObject WScript.Shell
$desktop = [Environment]::GetFolderPath("Desktop")
$shortcut = $wsh.CreateShortcut("$desktop\Antigravity Pet.lnk")
$shortcut.TargetPath = "$installDir\AgyPet.exe"
$shortcut.Description = "Antigravity Pet Desktop Companion"
$shortcut.Save()

# Create Start Menu Shortcut
$startMenu = [Environment]::GetFolderPath("Programs")
$smShortcut = $wsh.CreateShortcut("$startMenu\Antigravity Pet.lnk")
$smShortcut.TargetPath = "$installDir\AgyPet.exe"
$smShortcut.Description = "Antigravity Pet Desktop Companion"
$smShortcut.Save()

# Register Startup (Start with Windows)
Set-ItemProperty -Path "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run" -Name "AgyPet" -Value "$installDir\AgyPet.exe"

# Configure Global Antigravity Hooks cleanly (without escaped quotes)
$hooksDir = "$env:USERPROFILE\.gemini\config"
New-Item -ItemType Directory -Path $hooksDir -Force | Out-Null
$hooksJson = @"
{
  "pet": {
    "PreInvocation": [
      {
        "command": "$installDir\AgyPet.exe hook pre-invocation",
        "timeout": 5
      }
    ],
    "PreToolUse": [
      {
        "matcher": "run_command|write_to_file|replace_file_content",
        "hooks": [
          {
            "command": "$installDir\AgyPet.exe hook approve",
            "timeout": 600
          }
        ]
      },
      {
        "matcher": "view_file|search_web|read_url_content|manage_task|schedule|invoke_subagent",
        "hooks": [
          {
            "command": "$installDir\AgyPet.exe hook pre-status",
            "timeout": 5
          }
        ]
      }
    ],
    "PostToolUse": [
      {
        "matcher": "*",
        "hooks": [
          {
            "command": "$installDir\AgyPet.exe hook post-status",
            "timeout": 5
          }
        ]
      }
    ],
    "Stop": [
      {
        "command": "$installDir\AgyPet.exe hook done",
        "timeout": 5
      }
    ]
  }
}
"@
Set-Content -Path "$hooksDir\hooks.json" -Value $hooksJson

Write-Host "✅ Installation complete!" -ForegroundColor Green
Write-Host "Launching Antigravity Pet..." -ForegroundColor Yellow
Start-Process "$installDir\AgyPet.exe"
