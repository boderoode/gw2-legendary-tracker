@echo off
setlocal
if /i not "%~1"=="start" goto usage
if /i not "%~2"=="--newest" goto usage
if not "%~3"=="" goto usage

pushd "%~dp0" || exit /b 1
dotnet run --project src\Gw2LegendaryTracker.App --configuration Release
set "result=%errorlevel%"
popd
exit /b %result%

:usage
echo Usage: .\app.cmd start --newest 1>&2
exit /b 2
