@echo off
setlocal EnableExtensions DisableDelayedExpansion
title Mine Your Business - antek/wszystko
cd /d "C:\workspace\Mine_Your_Business" || goto fail
set "base=3c0a0bceed6897cdc4ea98765fa2f29dee965c52"
set "tree=5ad43697ee9034d4ea86ff3787272f295aa22855"
set "metas=Assets/_Game/Player/Fakes/FakeMiningTimer.cs.meta Assets/_Game/Player/Scripts/BeerMug.cs.meta Assets/_Game/Player/Scripts/MysteryDrink.cs.meta Assets/_Game/Player/Scripts/SpectatorCamera.cs.meta"
set "url=https://github.com/KubaCh7/Mine_Your_Business.git"
set "branch="
for /f "delims=" %%g in ('git branch --show-current') do set "branch=%%g"
if not "%branch%"=="antek/wszystko" goto fail
set "fetchurl="
set "pushurl="
for /f "delims=" %%g in ('git remote get-url origin') do set "fetchurl=%%g"
for /f "delims=" %%g in ('git remote get-url --push origin') do set "pushurl=%%g"
if not "%fetchurl%"=="%url%" goto fail
if not "%pushurl%"=="%url%" goto fail
git merge-base --is-ancestor %base% HEAD || goto fail
git diff --cached --quiet %tree% -- . ":(exclude)Assets/_Game/Player/Fakes/FakeMiningTimer.cs.meta" ":(exclude)Assets/_Game/Player/Scripts/BeerMug.cs.meta" ":(exclude)Assets/_Game/Player/Scripts/MysteryDrink.cs.meta" ":(exclude)Assets/_Game/Player/Scripts/SpectatorCamera.cs.meta" || goto fail
git diff --quiet -- Assets/_Game/Player Assets/_Game/Monsters || goto fail
for /f "delims=" %%h in ('git rev-parse HEAD') do set "current=%%h"
if not "%current%"=="%base%" (
  git rev-parse HEAD~1 | findstr /b /l "%base%" >nul || goto fail
  git diff --cached --quiet HEAD || goto fail
)
git lfs fsck || goto fail
if /i "%~1"=="--check" exit /b 0
if /i not "%~1"=="" goto fail
for %%f in (%metas%) do if not exist "%%f" goto needunity
:commit
for %%f in (%metas%) do findstr /b /c:"guid: " "%%f" >nul || goto fail
if "%current%"=="%base%" (
  git add -- %metas% || goto fail
  git diff --cached --check -- "*.cs" || goto fail
  git commit -m "Add monster attacks, wound care, drink interactions and updated test arena build" || goto fail
)
for /f "delims=" %%h in ('git rev-parse HEAD') do set "tip=%%h"
if not defined tip goto fail
git push origin %tip%:refs/heads/antek/wszystko || goto fail
git ls-remote --heads origin refs/heads/antek/wszystko | findstr /b /l "%tip%" >nul || goto fail
echo Potwierdzono publikacje %tip% na antek/wszystko.
git ls-remote origin "refs/pull/*/head" > "%TEMP%\MYB_Antek_PR_72862.txt" || goto fail
git ls-remote --heads origin "refs/heads/antek/*" > "%TEMP%\MYB_Antek_refs_72862.txt" || goto fail
set "remove="
call :candidate antek/player-movement 9368f32f023162d4c93f3a87d75834146f94d4cb || goto fail
call :candidate antek/mining 53d863d8fa7af71540d7fda81bf9e61db1543c4b || goto fail
call :candidate antek/heavy-crystal 96cdfa43625231743ebd50f4bbc3d1d671a66cda || goto fail
call :candidate antek/monster 72addb9b9c77b40d3f4cfb273ed86b9f239ac962 || goto fail
if defined remove (
  git push --atomic origin %remove% || goto fail
)
git ls-remote --heads origin "refs/heads/antek/*" || goto fail
git ls-remote --heads origin refs/heads/antek/wszystko | findstr /b /l "%tip%" >nul || goto fail
echo Zakonczono. Main pozostal bez zmian.
pause
exit /b 0
:candidate
git merge-base --is-ancestor %2 %tip% || exit /b 1
set "seen="
for /f "usebackq tokens=1,2" %%s in ("%TEMP%\MYB_Antek_refs_72862.txt") do if "%%t"=="refs/heads/%1" set "seen=%%s"
if not defined seen exit /b 0
if not "%seen%"=="%2" (
  echo Zachowano zmieniona galaz %1.
  exit /b 0
)
findstr /b /l "%2" "%TEMP%\MYB_Antek_PR_72862.txt" >nul
if not errorlevel 1 (
  echo Zachowano galaz powiazana z PR %1.
  exit /b 0
)
set "remove=%remove% :refs/heads/%1"
exit /b 0
:needunity
echo Brak plikow .meta. Uruchamiam import projektu w Unity 6000.3.31f1.
findstr /b /c:"m_EditorVersion: 6000.3.31f1" "ProjectSettings\ProjectVersion.txt" >nul || goto fail
set "editor=C:\Program Files\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe"
if not exist "%editor%" goto fail
start "" /wait "%editor%" -batchmode -nographics -quit -projectPath "%CD%" -logFile "%TEMP%\AntekUnityImport.log"
if errorlevel 1 goto fail
for %%f in (%metas%) do if not exist "%%f" goto fail
goto commit
:fail
echo Zatrzymano. Sprawdz komunikat powyzej. Nie wymuszaj push.
if /i not "%~1"=="--check" pause
exit /b 1
