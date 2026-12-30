# Read a short text aloud once and see how well dictation hears it through each microphone setup.
# The recordings stay in DictationEngine/bin/listen (ignored by git); delete that folder whenever you like.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$name = 'parakeet-tdt-0.6b-v2-Q8_0.gguf'
$model = @("$env:LOCALAPPDATA\agPod\models\$name") + @(Get-ChildItem "$env:USERPROFILE\.cache\huggingface\hub\models--handy-computer--parakeet-tdt-0.6b-v2-gguf\snapshots" -Directory -ErrorAction SilentlyContinue | ForEach-Object { Join-Path $_.FullName $name }) | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $model) { throw "The speech model isn't on this PC yet." }
dotnet run --project "$root\DictationEngine\Probe\DictationProbe.csproj" -c Release -v q -- read $model "$root\DictationEngine\bin\listen"
exit $LASTEXITCODE
