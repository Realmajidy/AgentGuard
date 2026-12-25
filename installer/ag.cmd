@echo off
setlocal
set "ROOT=%~dp0"
for %%I in ("%ROOT%..\data-v6") do set "AGENTGUARD_DATA_ROOT=%%~fI"
set "DRIVE=%~d0"
set "COMPONENT=%DRIVE%\Component"
if exist "%COMPONENT%\temp" set "TEMP=%COMPONENT%\temp"
set "TMP=%TEMP%"
if not defined DOTNET_ROOT if exist "%COMPONENT%\dotnet\dotnet.exe" set "DOTNET_ROOT=%COMPONENT%\dotnet"
if defined DOTNET_ROOT if not defined DOTNET_ROOT_X64 set "DOTNET_ROOT_X64=%DOTNET_ROOT%"
if exist "%COMPONENT%\dotnet-home" set "DOTNET_CLI_HOME=%COMPONENT%\dotnet-home"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
"%ROOT%src\AgentGuard.Daemon\AgentGuard.Daemon.exe" %*
exit /b %errorlevel%
