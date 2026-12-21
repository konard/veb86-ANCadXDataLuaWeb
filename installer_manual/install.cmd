@echo off
setlocal DisableDelayedExpansion
if not defined APPDATA goto :fail
set "REL=Autodesk\ApplicationPlugins\ANCadXDataLuaWeb.bundle"
set "SOURCE=%~dp0AppData\Roaming\%REL%"
set "TARGET=%APPDATA%\%REL%"

if not exist "%SOURCE%\PackageContents.xml" goto :fail
if exist "%TARGET%" (
    echo Already installed. Move the old bundle aside first to keep your profiles.
    goto :fail
)
robocopy "%SOURCE%" "%TARGET%" /E /R:1 /W:1 /NFL /NDL /NJH /NJS /NP
if errorlevel 8 goto :fail
echo Installed ANCadXDataLuaWeb. Start AutoCAD and run XDW_WEB.
if /i not "%~1"=="/quiet" pause
exit /b 0

:fail
echo Installation failed. See INSTALL.md.
if /i not "%~1"=="/quiet" pause
exit /b 1
