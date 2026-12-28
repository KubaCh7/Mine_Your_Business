# Optional Polish recognition for the Test_Antek prototype, Windows x64.
$ErrorActionPreference = 'Stop'
$root = Join-Path $env:LOCALAPPDATA 'MineYourBusiness\SpeechPL'
New-Item -ItemType Directory -Force -Path $root | Out-Null
function Install-SpeechArchive([string]$name, [string]$url, [string]$sha) {
    $file = Join-Path $root $name
    if (!(Test-Path -LiteralPath $file) -or (Get-FileHash -LiteralPath $file).Hash -ne $sha) {
        Invoke-WebRequest -Uri $url -OutFile $file
    }
    if ((Get-FileHash -LiteralPath $file).Hash -ne $sha) { throw "Invalid checksum for $name" }
    Expand-Archive -LiteralPath $file -DestinationPath $root -Force
}
Install-SpeechArchive 'vosk-win.zip' 'https://files.pythonhosted.org/packages/c0/4c/deb0861f7da9696f8a255f1731bb73e9412cca29c4b3888a3fcb2a930a59/vosk-0.3.45-py3-none-win_amd64.whl' '6994ddc68556c7e5730c3b6f6bad13320e3519b13ce3ed2aa25a86724e7c10ac'
Install-SpeechArchive 'polish.zip' 'https://alphacephei.com/vosk/models/vosk-model-small-pl-0.22.zip' 'C4CD16498EA544F446F9E9A55CBD602B71CFE5A2B6F2B0834D81E1B6FCE15F0D'
Write-Output 'Vosk PL installed for the local user.'
