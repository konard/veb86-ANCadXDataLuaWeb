@echo off
setlocal DisableDelayedExpansion
if not defined APPDATA goto :fail
set "TARGET=%APPDATA%\Autodesk\ApplicationPlugins\ANCadXDataLuaWeb.bundle"
if not exist "%TARGET%" exit /b 0
if not exist "%TARGET%\PackageContents.xml" goto :fail
if /i not "%~1"=="/quiet" (
    choice /M "Delete ANCadXDataLuaWeb including profiles, settings and exports"
    if errorlevel 2 exit /b 0
    if not errorlevel 1 exit /b 1
)
rmdir /s /q "%TARGET%"
if exist "%TARGET%" goto :fail
echo Removed ANCadXDataLuaWeb.
if /i not "%~1"=="/quiet" pause
exit /b 0

:fail
echo Removal failed. Close AutoCAD and see INSTALL.md.
if /i not "%~1"=="/quiet" pause
exit /b 1
