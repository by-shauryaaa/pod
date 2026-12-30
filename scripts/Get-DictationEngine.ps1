# Fetches the dictation engine that GitHub Actions built from DictationEngine/ into DictationEngine/bin (ignored by git).
# Needs the GitHub CLI, signed in. GitHub keeps the files for 90 days: after that, run the "Dictation engine" workflow again.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$run = gh run list --repo by-shauryaaa/pod --workflow dictation-engine.yml --status success --limit 1 --json databaseId --jq '.[0].databaseId'
if (-not $run) { throw "No finished engine build. Run the 'Dictation engine' workflow first." }
foreach ($rid in 'win-arm64', 'win-x64') {
    $folder = Join-Path $root "DictationEngine\bin\$rid"
    if (Test-Path $folder) { Remove-Item $folder -Recurse -Force }
    gh run download $run --repo by-shauryaaa/pod --name "pod-speech-$rid" --dir $folder
    if ($LASTEXITCODE -ne 0) { throw "Couldn't download the $rid engine." }
    '{0}  {1:N0} bytes' -f $rid, (Get-Item "$folder\pod-speech.dll").Length
}
