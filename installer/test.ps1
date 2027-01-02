# Installs, starts, reinstalls and removes the game for real. Only for a throwaway Windows, like the one of GitHub Actions.
param([string]$Out = "shots")
$ErrorActionPreference = "Stop"
New-Item -ItemType Directory -Force $Out | Out-Null
$setup = (Resolve-Path "$PSScriptRoot/bin/MineYourBusiness-Setup.exe").Path
$app = "$env:LOCALAPPDATA\Programs\Mine Your Business"
$menu = "$([Environment]::GetFolderPath('Programs'))\Mine Your Business.lnk"
$desk = "$([Environment]::GetFolderPath('DesktopDirectory'))\Mine Your Business.lnk"
$reg = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\MineYourBusiness"
$save = "$env:USERPROFILE\AppData\LocalLow\DefaultCompany\Mine Your Business\marker.txt"
$script:bad = 0
function Check($what, $ok) { if ($ok) { "ok    $what" } else { "FAIL  $what"; $script:bad++ } }
function Setup($list) { $p = Start-Process $setup $list -PassThru; $null = $p.Handle; if (!$p.WaitForExit(180000)) { $p.Kill(); return 99 }; $p.ExitCode }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
function Shot($name) {
    $b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $i = New-Object System.Drawing.Bitmap $b.Width, $b.Height
    $g = [System.Drawing.Graphics]::FromImage($i); $g.CopyFromScreen(0, 0, 0, 0, $i.Size); $i.Save("$Out/$name.png"); $g.Dispose(); $i.Dispose()
}
function Closed { Get-Process MineYourBusiness -ErrorAction SilentlyContinue | Stop-Process -Force; Start-Sleep 2 }

New-Item -ItemType Directory -Force (Split-Path $save) | Out-Null; "keep me" | Set-Content $save

"--- the window"
$w = Start-Process $setup -PassThru; Start-Sleep 4; Shot "1-ready"
$shell = New-Object -ComObject WScript.Shell
Check "window has focus" $shell.AppActivate($w.Id)
$shell.SendKeys("{ENTER}"); Start-Sleep -Milliseconds 1500; Shot "2-working"
for ($i = 0; $i -lt 120 -and !(Test-Path $reg); $i++) { Start-Sleep 1 }
Start-Sleep 2; Shot "3-done"
Check "game files" ((Test-Path "$app\MineYourBusiness.exe") -and (Test-Path "$app\MineYourBusiness_Data\globalgamemanagers"))
Check "no work folder left" (!(Test-Path "$app\_update"))
Check "desktop shortcut" (Test-Path $desk)
$link = $shell.CreateShortcut($menu)
Check "start menu shortcut leads to the game" ($link.TargetPath -eq "$app\MineYourBusiness.exe" -and $link.WorkingDirectory -eq $app)
$found = @(); for ($i = 0; $i -lt 20 -and !$found; $i++) { Start-Sleep 1; $found = @(Get-StartApps | Where-Object Name -eq "Mine Your Business") }
Check "Windows lists it among its apps, which is what search looks through" ($found.Count -eq 1)
$found | Format-List
Get-ItemProperty $reg | Format-List Display*, Uninstall*, Quiet*, EstimatedSize, InstallLocation
$null = $shell.AppActivate($w.Id); $shell.SendKeys("{ENTER}"); Start-Sleep 6
Check "PLAY starts the game" ([bool](Get-Process MineYourBusiness -ErrorAction SilentlyContinue))
Check "the window closes after PLAY" $w.HasExited
Shot "4-game"
Check "no install over a running game" ((Setup "/quiet") -eq 1)
Check "no removal of a running game" ((Setup "/uninstall /quiet") -eq 1)
Closed

"--- over an old copy"
"junk" | Set-Content "$app\UnityPlayer.dll"
Remove-Item $desk
Check "installs again" ((Setup "/quiet") -eq 0)
Check "broken file repaired" ((Get-Item "$app\UnityPlayer.dll").Length -gt 1MB)
Check "quiet install makes no desktop shortcut" (!(Test-Path $desk))
Start-Process $menu; Start-Sleep 6
Check "the shortcut starts the game" ([bool](Get-Process MineYourBusiness -ErrorAction SilentlyContinue))
Closed

"--- no internet"
$hosts = "$env:SystemRoot\System32\drivers\etc\hosts"; $before = Get-Content $hosts -Raw
Add-Content $hosts "`n127.0.0.1 api.github.com"; Clear-DnsClientCache
$w = Start-Process $setup -PassThru; Start-Sleep 3; $null = $shell.AppActivate($w.Id); $shell.SendKeys("{ENTER}"); Start-Sleep 6; Shot "5-offline"
$shell.SendKeys("{ESC}"); Start-Sleep 2; Check "closes after a failure" $w.HasExited
Set-Content $hosts $before; Clear-DnsClientCache
Check "the old copy is still whole" ((Test-Path "$app\MineYourBusiness.exe") -and !(Test-Path "$app\_update"))

"--- removal, the way Windows settings do it"
"from an update" | Set-Content "$app\NewFile.dll"
cmd /c (Get-ItemProperty $reg).QuietUninstallString
for ($i = 0; $i -lt 30 -and (Test-Path $reg); $i++) { Start-Sleep 1 }
Check "folder gone" (!(Test-Path $app))
Check "shortcut gone" (!(Test-Path $menu))
Check "entry gone" (!(Test-Path $reg))
Check "saves stay" (Test-Path $save)
Start-Sleep 8; Check "no copy of the uninstaller left" (!(Get-ChildItem $env:TEMP -Filter "myb-uninstall-*"))
if (Test-Path "$env:TEMP\myb-setup-error.txt") { "last quiet error:"; Get-Content "$env:TEMP\myb-setup-error.txt" }
"$script:bad failed"; exit $script:bad
