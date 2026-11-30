@echo off
setlocal
set ROOT=%~dp0..
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set OUT=%ROOT%\Build\Release
set MANIFEST=%ROOT%\Installer\Setup.manifest
set SRC=%ROOT%\Installer\Setup.cs
set PLUGIN=%ROOT%\Build\Plugin\MscCoop.dll
set PROTOCOL=%ROOT%\Build\Plugin\MscCoop.Protocol.dll
set LAUNCHER=%OUT%\MSC-Coop-Launcher.exe
set UPDATER=%OUT%\SummerLinkUpdater.exe
set LOADERZIP=%ROOT%\Dependencies\MSCLoader-1.4.2.zip
set WRECKZIP=%ROOT%\Dependencies\WreckMP-Public-0.2.15.zip
set BINDING=%OUT%\WreckMP-MachineBinding.sha256

if not exist "%CSC%" (
  echo .NET Framework compiler not found.
  exit /b 1
)
if not exist "%OUT%" mkdir "%OUT%"
if not exist "%PLUGIN%" (
  echo MSC Coop plugin missing. Build the plugin first.
  exit /b 1
)
if not exist "%PROTOCOL%" (
  echo MSC Coop protocol missing. Build the plugin first.
  exit /b 1
)
if not exist "%LAUNCHER%" (
  echo MSC Coop Launcher missing. Build the launcher first.
  exit /b 1
)
if not exist "%LOADERZIP%" (
  echo MSCLoader 1.4.2 package missing in Dependencies.
  exit /b 1
)
if not exist "%WRECKZIP%" (
  echo WreckMP 0.2.15 package missing in Dependencies.
  exit /b 1
)
if not exist "%BINDING%" (
  echo WreckMP machine binding marker missing. Run Build\PrepareEmbeddedInstaller0215.ps1 first.
  exit /b 1
)

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32manifest:"%MANIFEST%" ^
 /out:"%OUT%\MSC-Coop-Setup-0.2.17-dev.exe" ^
 /reference:System.dll ^
 /reference:System.Core.dll ^
 /reference:System.Windows.Forms.dll ^
 /reference:System.Drawing.dll ^
 /reference:System.IO.Compression.dll ^
 /reference:System.IO.Compression.FileSystem.dll ^
 /resource:"%PLUGIN%",MscCoop.Plugin.dll ^
 /resource:"%PROTOCOL%",MscCoop.Protocol.dll ^
 /resource:"%LAUNCHER%",MSC-Coop-Launcher.exe ^
 /resource:"%UPDATER%",SummerLinkUpdater.exe ^
 /resource:"%LOADERZIP%",MSCLoader.zip ^
 /resource:"%WRECKZIP%",WreckMP-Public.zip ^
 /resource:"%BINDING%",WreckMP-MachineBinding.sha256 ^
 "%SRC%"
if errorlevel 1 exit /b 1

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
 /out:"%OUT%\MSC-Coop-Setup-Test-0.2.17-dev.exe" ^
 /reference:System.dll ^
 /reference:System.Core.dll ^
 /reference:System.Windows.Forms.dll ^
 /reference:System.Drawing.dll ^
 /reference:System.IO.Compression.dll ^
 /reference:System.IO.Compression.FileSystem.dll ^
 /resource:"%PLUGIN%",MscCoop.Plugin.dll ^
 /resource:"%PROTOCOL%",MscCoop.Protocol.dll ^
 /resource:"%LAUNCHER%",MSC-Coop-Launcher.exe ^
 /resource:"%UPDATER%",SummerLinkUpdater.exe ^
 /resource:"%LOADERZIP%",MSCLoader.zip ^
 /resource:"%WRECKZIP%",WreckMP-Public.zip ^
 /resource:"%BINDING%",WreckMP-MachineBinding.sha256 ^
 "%SRC%"
if errorlevel 1 exit /b 1

echo.
echo MSC Coop unified setup compiled: WreckMP and MSCLoader embedded.
echo Same-PC install uses embedded WreckMP; other PCs download their own package automatically.
echo Production: %OUT%\MSC-Coop-Setup-0.2.17-dev.exe
echo Self-test:  %OUT%\MSC-Coop-Setup-Test-0.2.17-dev.exe
endlocal


