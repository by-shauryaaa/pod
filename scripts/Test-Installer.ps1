# Installs pod, dictates with it, and uninstalls it while its engine is busy. Uninstalling erases pod's settings, sign-ins and
# model, so this only runs on GitHub's throwaway machines (.github/workflows/installer.yml), never on a PC someone uses.
param([Parameter(Mandatory)][string]$Setup, [Parameter(Mandatory)][string]$Tests, [Parameter(Mandatory)][string]$Model)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'This erases everything pod stored. It only runs on a GitHub-hosted machine.' }
$app = "$env:LOCALAPPDATA\agPod"; $exe = "$app\AgyPet.exe"; $run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$failed = 0
function Check([bool]$ok, [string]$what) { if ($ok) { "ok  $what" } else { $script:failed++; "FAILED  $what" } }
function PodProcesses { @(Get-Process AgyPet -ErrorAction SilentlyContinue) }

Check (-not (Test-Path $app)) 'a clean machine'
$p = Start-Process $Setup '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /TASKS=startupicon' -PassThru -Wait
Check ($p.ExitCode -eq 0 -and (Test-Path $exe)) 'installs'
Check ((Get-ItemProperty $run).AgyPet -like "*$exe*") 'starts with Windows'
Check ((Get-Content "$app\THIRD-PARTY-LICENSES" -Raw) -match 'transcribe\.cpp') 'the licences came along'

# The installed program, saying what it hears. The sentence comes from Windows' own voice.
$clips = New-Item -ItemType Directory "$env:RUNNER_TEMP\clips"
powershell -NoProfile -Command @"
Add-Type -AssemblyName System.Speech
`$v = New-Object System.Speech.Synthesis.SpeechSynthesizer
`$v.SetOutputToWaveFile('$clips\one.wav', (New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000, 'Sixteen', 'Mono')))
`$v.Speak('Can you send me the two files before lunch? I want to check them too.'); `$v.Dispose()
"@
$shared = "$env:USERPROFILE\.cache\huggingface\hub\models--handy-computer--cohere-transcribe-2.0-nano-gguf\snapshots\test"
New-Item -ItemType Directory $shared | Out-Null
Copy-Item $Model $shared
$clock = [Diagnostics.Stopwatch]::StartNew()
$heard = & $Tests --dictation-hear $exe $clips.FullName | Out-String
"Heard in $([int]$clock.ElapsedMilliseconds) ms: $heard"
Check ($heard -match 'two files before lunch') 'the installed engine understands speech'

# pod running, with a model of its own that its engine has open.
New-Item -ItemType Directory "$app\models" | Out-Null
$own = "$app\models\$(Split-Path $Model -Leaf)"
Copy-Item $Model $own
$opened = Get-Date
Start-Process $exe
$info = [Diagnostics.ProcessStartInfo]::new($exe, 'dictation-engine'); $info.RedirectStandardInput = $info.RedirectStandardOutput = $true; $info.UseShellExecute = $false
$engine = [Diagnostics.Process]::Start($info)
$path = [Text.Encoding]::UTF8.GetBytes($own)
$in = $engine.StandardInput.BaseStream
$in.WriteByte(1); $in.Write([BitConverter]::GetBytes(1), 0, 4); $in.Write([BitConverter]::GetBytes($path.Length), 0, 4); $in.Write($path, 0, $path.Length); $in.Flush()
$kind = $engine.StandardOutput.BaseStream.ReadByte()
Check ($kind -eq 10) 'the engine loaded the model'
Start-Sleep 5
Check ((PodProcesses).Count -eq 2) 'pod and its engine are running'
# Its first settings are saved at the very end of starting up, which can take a while on these machines.
while (-not (Test-Path "$env:APPDATA\agPod\config.json") -and ((Get-Date) - $opened).TotalSeconds -lt 30) { Start-Sleep -Milliseconds 100 }
$made = Test-Path "$env:APPDATA\agPod\config.json"
$when = if ($made) { "after $([int]((Get-Item "$env:APPDATA\agPod").CreationTime - $opened).TotalMilliseconds) ms" } else { 'not in 30 s' }
Check $made "pod saved its first settings ($when)"
if (-not $made) {
    Get-Process AgyPet -ErrorAction SilentlyContinue | Format-Table Id, StartTime, CPU, Responding, MainWindowTitle | Out-String
    Get-ChildItem $env:APPDATA -Filter ag* -Recurse -ErrorAction SilentlyContinue | Select-Object -ExpandProperty FullName
    Get-Content "$env:APPDATA\agPod\*crash.log" -ErrorAction SilentlyContinue
    Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Level = 1, 2; StartTime = (Get-Date).AddMinutes(-2) } -ErrorAction SilentlyContinue | Format-List TimeCreated, ProviderName, Message | Out-String
}
Set-Content "$app\mine.txt" 'not pod''s'

$p = Start-Process "$app\unins000.exe" '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
for ($i = 0; $i -lt 30 -and (Test-Path $exe); $i++) { Start-Sleep 1 }
Check (-not (Test-Path $exe)) 'uninstalls while running'
Check ((PodProcesses).Count -eq 0) 'nothing keeps running'
Check (-not (Test-Path "$app\models")) 'the 528 MB model is gone'
Check (-not (Get-ItemProperty $run).AgyPet) 'no longer starts with Windows'
$left = @(Get-ChildItem $app, "$env:APPDATA\agPod", "$env:APPDATA\AgyPet" -Recurse -File -ErrorAction SilentlyContinue).FullName
Check ("$left" -eq "$app\mine.txt") "only the file that isn't pod's is left: $left"
Check (Test-Path "$shared\$(Split-Path $Model -Leaf)") "another app's copy of the model stays"
if ($failed) { throw "$failed checks failed." }
