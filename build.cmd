@echo off
rem Builds out\TicketWatch.exe on Windows with the C# compiler that comes with the .NET Framework
rem (built into Windows 10/11 - nothing to install). Just double-click this file.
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
set "SOUNDS="
for %%f in (src\sounds\*.wav) do set "SOUNDS=!SOUNDS! /resource:src\sounds\%%~nxf,TicketWatch.sounds.%%~nxf"
for %%f in (src\lang\*.txt) do set "SOUNDS=!SOUNDS! /resource:src\lang\%%~nxf,TicketWatch.lang.%%~nxf"

if not exist out mkdir out
echo Building %OUT% ...
"%CSC%" /nologo /codepage:65001 /target:winexe /optimize+ /platform:anycpu /out:%OUT% /win32icon:src\app.ico ^
  /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ^
  /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll ^
  /reference:Microsoft.VisualBasic.dll ^
  /resource:src\grab.js,TicketWatch.grab.js /resource:src\pick.js,TicketWatch.pick.js /resource:src\outline.js,TicketWatch.outline.js ^
  !SOUNDS! ^
  src\*.cs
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
