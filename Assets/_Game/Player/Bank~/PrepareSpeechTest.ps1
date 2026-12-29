$ErrorActionPreference='Stop'
if (!(Test-Path -LiteralPath 'Assets/_Game/Monsters')) { throw 'Run from the root of the Unity project.' }
New-Item -ItemType Directory -Force -Path 'Logs' | Out-Null
$voice=New-Object -ComObject SAPI.SpVoice
$token=New-Object -ComObject SAPI.SpObjectToken
$token.SetId('HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices\Tokens\MSTTS_V110_plPL_PaulinaM')
$voice.Voice=$token
$voice.Voice.GetDescription()
$idx=0
foreach ($word in @('Chodź tu', 'Nie chodź tu', 'Tutaj jestem', 'Pomóż mi', 'Tu jest potwór', 'Chodź do mnie')){
$stream=New-Object -ComObject SAPI.SpFileStream
$format=New-Object -ComObject SAPI.SpAudioFormat
$format.Type=18
$stream.Format=$format
$stream.Open((Join-Path $PWD "Logs\polski$idx.wav"),3,$false)
$voice.AudioOutputStream=$stream
$voice.Speak($word) | Out-Null
$stream.Close()
$idx++
}
Get-ChildItem Logs/polski* | Select-Object Name,Length
