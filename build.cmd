@echo off
rem Builds out\TicketWatch.exe on Windows with the C# compiler that comes with the .NET Framework
rem (built into Windows 10/11 - nothing to install). Just double-click this file.
rem
rem   build.cmd           public build (no personal details)       -> out\TicketWatch.exe
rem   build.cmd private   personal build with built-in Discord etc. -> out\private\TicketWatch.exe
rem                       (details come from private\PrivateDefaults.cs, which never goes to GitHub)
setlocal enabledelayedexpansion
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if not exist "%CSC%" set "CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe"
if not exist "%CSC%" (
  echo Couldn't find the .NET Framework C# compiler ^(csc.exe^).
  echo Use the ready-made TicketWatch.exe from the Releases page instead.
  goto :end
)

set "OUT=out\TicketWatch.exe"
set "EXTRA="
if /i "%~1"=="private" (
  if not exist private\PrivateDefaults.cs (
    if not exist private mkdir private
    (
      echo namespace TicketWatch
      echo {
      echo     // PRIVATE - this folder is in .gitignore and never goes to GitHub.
      echo     // Fill in the details to build into your personal copy, then run: build.cmd private
      echo     static class BuildDefaults
      echo     {
      echo         public const string DiscordWebhook = "";
      echo         public const string DiscordUserId = "";
      echo     }
      echo }
    ) > private\PrivateDefaults.cs
    echo Created private\PrivateDefaults.cs - open it, fill in the Discord details, then run "build.cmd private" again.
    goto :end
  )
  set "OUT=out\private\TicketWatch.exe"
  set "EXTRA=/define:PRIVATE_BUILD private\*.cs"
  if not exist out\private mkdir out\private
)

set "SOUNDS="
for %%f in (src\sounds\*.wav) do set "SOUNDS=!SOUNDS! /resource:src\sounds\%%~nxf,TicketWatch.sounds.%%~nxf"

if not exist out mkdir out
echo Building %OUT% ...
"%CSC%" /nologo /target:winexe /optimize+ /platform:anycpu /out:%OUT% /win32icon:src\app.ico ^
  /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll ^
  /reference:Microsoft.VisualBasic.dll ^
  /resource:src\grab.js,TicketWatch.grab.js /resource:src\pick.js,TicketWatch.pick.js /resource:src\outline.js,TicketWatch.outline.js ^
  !SOUNDS! ^
  src\*.cs !EXTRA!
if errorlevel 1 (
  echo.
  echo Build FAILED - see the messages above.
) else (
  echo.
  echo Done: %CD%\%OUT%
)

:end
echo.
pause
