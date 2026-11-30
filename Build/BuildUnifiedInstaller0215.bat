@echo off
setlocal
set ROOT=%~dp0..
set CSC=C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe
set OUT=%ROOT%\Build\Release
set MANIFEST=%ROOT%\Installer\Setup.manifest
set SRC=%ROOT%\Installer\Setup.cs
set ICON=%ROOT%\Launcher\SummerLink-icon.ico
set PLUGIN=%ROOT%\Build\Plugin\MscCoop.dll
set PROTOCOL=%ROOT%\Build\Plugin\MscCoop.Protocol.dll
set LAUNCHER=%OUT%\MSC-Coop-Launcher.exe
set UPDATER=%OUT%\SummerLinkUpdater.exe
set LOADER_SOURCE=%ROOT%\Dependencies\MSCLoader-1.4.2.zip
set LOADERZIP=%ROOT%\Dependencies\MSCLoader-1.4.2-SummerLink.zip
set WRECK_SOURCE=%ROOT%\Dependencies\WreckMP-Public-0.2.15.zip
set WRECKZIP=%ROOT%\Dependencies\WreckMP-Public-0.2.15-SummerLink.zip
set BINDING=%OUT%\WreckMP-MachineBinding.sha256

if not exist "%CSC%" (
  echo .NET Framework compiler not found.
  exit /b 1
)
if not exist "%ICON%" (
  echo SummerLink Windows icon missing. Run Build\GenerateSummerLinkIcon.ps1 first.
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
  echo SummerLink Launcher missing. Build the launcher first.
  exit /b 1
)
if not exist "%LOADER_SOURCE%" (
  echo Official MSCLoader 1.4.2 archive missing in Dependencies.
  exit /b 1
)
if not exist "%WRECK_SOURCE%" (
  echo Official WreckMP 0.2.15 archive missing in Dependencies.
  exit /b 1
)
echo Building deterministic archive preparation tool...
"%CSC%" /nologo /target:exe /out:"%OUT%\PrepareInstallerArchives.exe" /reference:System.dll /reference:System.Core.dll /reference:System.IO.Compression.dll "%ROOT%\Build\PrepareInstallerArchives.cs"
if errorlevel 1 exit /b 1
"%OUT%\PrepareInstallerArchives.exe" "%ROOT%"
if errorlevel 1 exit /b 1
if not exist "%LOADERZIP%" (
  echo Minimal MSCLoader payload was not created.
  exit /b 1
)
if not exist "%WRECKZIP%" (
  echo Minimal WreckMP payload was not created.
  exit /b 1
)
if not exist "%BINDING%" (
  echo WreckMP machine binding marker missing. Run Build\PrepareEmbeddedInstaller0215.ps1 first.
  exit /b 1
)

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32manifest:"%MANIFEST%" ^
 /out:"%OUT%\SummerLink-Setup-0.2.38.exe" ^
 /win32icon:"%ICON%" ^
 /reference:System.dll ^
 /reference:System.Core.dll ^
 /reference:System.Windows.Forms.dll ^
 /reference:System.Drawing.dll ^
 /reference:System.IO.Compression.dll ^
 /reference:System.IO.Compression.FileSystem.dll ^
 /resource:"%ICON%",SummerLink-icon.ico ^
 /resource:"%PLUGIN%",MscCoop.Plugin.dll ^
 /resource:"%PROTOCOL%",MscCoop.Protocol.dll ^
 /resource:"%LAUNCHER%",MSC-Coop-Launcher.exe ^
 /resource:"%UPDATER%",SummerLinkUpdater.exe ^
 /resource:"%ROOT%\Launcher\SummerLink-logo.png",SummerLink-logo.png ^
 /resource:"%LOADERZIP%",MSCLoader.zip ^
 /resource:"%WRECKZIP%",WreckMP-Public.zip ^
 /resource:"%BINDING%",WreckMP-MachineBinding.sha256 ^
 "%SRC%"
if errorlevel 1 exit /b 1

"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 ^
 /out:"%OUT%\SummerLink-Setup-Test-0.2.38.exe" ^
 /win32icon:"%ICON%" ^
 /reference:System.dll ^
 /reference:System.Core.dll ^
 /reference:System.Windows.Forms.dll ^
 /reference:System.Drawing.dll ^
 /reference:System.IO.Compression.dll ^
 /reference:System.IO.Compression.FileSystem.dll ^
 /resource:"%ICON%",SummerLink-icon.ico ^
 /resource:"%PLUGIN%",MscCoop.Plugin.dll ^
 /resource:"%PROTOCOL%",MscCoop.Protocol.dll ^
 /resource:"%LAUNCHER%",MSC-Coop-Launcher.exe ^
 /resource:"%UPDATER%",SummerLinkUpdater.exe ^
 /resource:"%ROOT%\Launcher\SummerLink-logo.png",SummerLink-logo.png ^
 /resource:"%LOADERZIP%",MSCLoader.zip ^
 /resource:"%WRECKZIP%",WreckMP-Public.zip ^
 /resource:"%BINDING%",WreckMP-MachineBinding.sha256 ^
 "%SRC%"
if errorlevel 1 exit /b 1

powershell -NoProfile -ExecutionPolicy Bypass -File "%ROOT%\Build\BuildSummerLinkUpdate.ps1"
if errorlevel 1 exit /b 1

echo.
echo SummerLink unified setup compiled: WreckMP and MSCLoader embedded; transparent icon and update package verified.
echo Same-PC install uses embedded WreckMP; other PCs download their own package automatically.
echo Production: %OUT%\SummerLink-Setup-0.2.38.exe
echo Self-test:  %OUT%\SummerLink-Setup-Test-0.2.38.exe
endlocal


