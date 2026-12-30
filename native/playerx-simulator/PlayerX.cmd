@echo off
setlocal
cd /d "%~dp0" || exit /b 1
set "EDITOR=%ProgramFiles%\Unity\Hub\Editor\6000.3.31f1\Editor\Unity.exe"
if not exist "%EDITOR%" (
    echo Open this folder with Unity Hub using Unity 6000.3.31f1.
    echo The editor was not found in the default installation folder.
    pause
    exit /b 1
)
if not exist "Assets\PlayerX\Scenes\Practice.unity" exit /b 1
echo PlayerX practice - Unity 6000.3.31f1
echo 1. Open project in the Editor
echo 2. Capture actual Editor camera views and compare graphics profiles
echo 3. Build Windows x64 development player
echo 4. Build Android ARM64 development APK
echo 5. Exit
echo Close this project in Unity before using a batch option.
choice /C 12345 /N /M "Choose 1-5 "
if errorlevel 5 exit /b 0
if errorlevel 4 goto android
if errorlevel 3 goto windows
if errorlevel 2 goto capture
if not errorlevel 1 exit /b 1
start "" "%EDITOR%" -projectPath "%CD%"
exit /b 0
:android
set "ARGS=-buildTarget Android -executeMethod PlayerX.Editor.PracticeBuild.Android"
set "OUT=Android"
goto build
:windows
set "ARGS=-buildTarget Win64 -executeMethod PlayerX.Editor.PracticeBuild.Windows"
set "OUT=Windows"
goto build
:capture
set "ARGS=-executeMethod PlayerX.Editor.PracticeCapture.Run"
set "OUT=VisualChecks"
:build
if not exist "Builds" mkdir "Builds"
set "LOG=%CD%\Builds\%OUT%-%RANDOM%.log"
"%EDITOR%" -batchmode -quit -projectPath "%CD%" %ARGS% -logFile "%LOG%"
if errorlevel 1 goto failed
if not exist "Builds\%OUT%" goto failed
start "" explorer.exe "%CD%\Builds\%OUT%"
exit /b 0
:failed
echo Check your Unity license, installed build modules and this log
echo "%LOG%"
pause
exit /b 1
