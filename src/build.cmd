@echo off
setlocal
cd /d "%~dp0"
set "dotnet=%ProgramW6432%\dotnet\dotnet.exe"
if not exist "%dotnet%" set "dotnet=dotnet"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
"%dotnet%" restore CleanLite.csproj --source .
if errorlevel 1 exit /b 1
"%dotnet%" publish CleanLite.csproj -c Release --no-restore -o "..\Release" -p:UseSharedCompilation=false
if errorlevel 1 exit /b 1
echo Built ..\Release\CleanLite.exe
