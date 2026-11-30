@echo off
setlocal
set ROOT=%~dp0..
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set OUT=%ROOT%\Build\Release
if not exist "%CSC%" (
  echo .NET Framework 4 C# compiler not found.
  exit /b 1
)
if not exist "%OUT%" mkdir "%OUT%"
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
 /out:"%OUT%\MSC-Coop-Launcher.exe" ^
 /reference:System.Windows.Forms.dll ^
 /reference:System.Drawing.dll ^
 "%ROOT%\Launcher\Program.cs"
if errorlevel 1 exit /b 1
copy /Y "%ROOT%\Launcher\Changelog.txt" "%OUT%\Changelog.txt" >nul
if errorlevel 1 exit /b 1
copy /Y "%OUT%\MSC-Coop-Launcher.exe" "%ROOT%\Launcher\MSC-Coop-Launcher.exe" >nul
if errorlevel 1 exit /b 1
echo.
echo MSC Coop Redesigned Launcher compiled successfully.
echo Output: %OUT%\MSC-Coop-Launcher.exe
endlocal