@echo off
setlocal EnableExtensions

cd /d "%~dp0"

set "PROJECT=%~dp0DocumentTools.csproj"
set "OUTPUT=%~dp0publish"
set "EXE=%OUTPUT%\DocumentTools.exe"

cls
echo ================================================
echo        Document Tools - Single EXE Publish
echo ================================================
echo.

echo Projekt:
echo   %PROJECT%
echo.

if not exist "%PROJECT%" (
    echo [GRESKA] WatermarkApp.csproj nije pronadjen.
    echo.
    echo Ovaj BAT mora biti u istom folderu kao WatermarkApp.csproj.
    echo.
    pause
    exit /b 1
)

where dotnet >nul 2>nul
if errorlevel 1 (
    echo [GRESKA] dotnet nije pronadjen u PATH-u.
    echo Instaliraj .NET 10 SDK ili pokreni BAT na racunalu na kojem dotnet build radi.
    echo.
    pause
    exit /b 1
)

echo [1/4] Ciscenje starog publish foldera...
if exist "%OUTPUT%" rmdir /s /q "%OUTPUT%"
mkdir "%OUTPUT%"
if errorlevel 1 (
    echo [GRESKA] Nije moguce napraviti publish folder.
    echo.
    pause
    exit /b 1
)

echo.
echo [2/4] Restore za win-x64...
dotnet restore "%PROJECT%" -r win-x64
if errorlevel 1 goto :publish_failed

echo.
echo [3/4] Release publish - self-contained single EXE...
dotnet publish "%PROJECT%" ^
  -c Release ^
  -r win-x64 ^
  --self-contained true ^
  --no-restore ^
  -o "%OUTPUT%" ^
  -p:PublishSingleFile=true ^
  -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:IncludeAllContentForSelfExtract=true ^
  -p:PublishTrimmed=false ^
  -p:DebugType=None ^
  -p:DebugSymbols=false

if errorlevel 1 goto :publish_failed

echo.
echo [4/4] Provjera rezultata...
if not exist "%EXE%" (
    echo [GRESKA] Publish je zavrsio bez prijavljene greske,
    echo ali DocumentTools.exe nije pronadjen ovdje:
    echo   %EXE%
    echo.
    echo Sadrzaj publish foldera:
    dir /b "%OUTPUT%"
    echo.
    pause
    exit /b 1
)

echo.
echo ================================================
echo PUBLISH USPJESAN
echo ================================================
echo.
echo Gotova aplikacija:
echo   %EXE%
echo.
for %%A in ("%EXE%") do echo Velicina: %%~zA bytes

echo.
echo Otvaram publish folder...
start "" "%OUTPUT%"

echo.
echo Mozes distribuirati DocumentTools.exe kao jednu datoteku.
echo Native biblioteke se po potrebi privremeno raspakiravaju pri pokretanju.
echo.
pause
exit /b 0

:publish_failed
echo.
echo ================================================
echo PUBLISH NIJE USPIO
echo ================================================
echo.
echo Procitaj gresku iznad i posalji mi cijeli output ako se ponovi.
echo.
pause
exit /b 1
