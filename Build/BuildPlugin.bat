@echo off
setlocal

set ROOT=%~dp0..
set MSC=C:\Program Files (x86)\Steam\steamapps\common\My Summer Car\mysummercar_Data\Managed
set LOADER=%ROOT%\Dependencies\MSCLoader-1.4.2-Extracted\Managed
set CSC=C:\Windows\Microsoft.NET\Framework64\v3.5\csc.exe
set OUT=%ROOT%\Build\Plugin

if not exist "%OUT%" mkdir "%OUT%"
if not exist "%CSC%" (
  echo C# compiler not found: %CSC%
  exit /b 1
)

"%CSC%" /nologo /target:library /platform:anycpu /optimize+ ^
 /out:"%OUT%\MscCoop.dll" ^
 /reference:"%MSC%\UnityEngine.dll" ^
 /reference:"%MSC%\0Harmony.dll" ^
 /reference:"%MSC%\Assembly-CSharp-firstpass.dll" ^
 /reference:"%MSC%\Assembly-CSharp.dll" ^
 /reference:"%MSC%\PlayMaker.dll" ^
 /reference:"%LOADER%\MSCLoader.dll" ^
 /reference:"%ROOT%\Build\MscCoop.Protocol.dll" ^
 "%ROOT%\Plugin\PlayMakerVariableCodec.cs" ^
 "%ROOT%\Plugin\PlayerAppearance.cs" ^
 "%ROOT%\Plugin\RemotePlayerAvatarManager.cs" ^
 "%ROOT%\Plugin\LauncherBridge.cs" ^
 "%ROOT%\Plugin\InGameMenu.cs" ^
 "%ROOT%\Plugin\WorldEntityBridge.cs" ^
 "%ROOT%\Plugin\SatsumaSyncBridge.cs" ^
 "%ROOT%\Plugin\StaticFsmSyncBridge.cs" ^
 "%ROOT%\Plugin\BoatPassengerExitFix.cs" ^
 "%ROOT%\Plugin\SummerLinkFeatureSync.cs" ^
 "%ROOT%\Plugin\SummerLinkTransport.cs" ^
 "%ROOT%\Plugin\MscCoopMod.cs" ^
 "%ROOT%\Plugin\AssemblyInfo.cs"

if errorlevel 1 exit /b 1

copy /Y "%ROOT%\Build\MscCoop.Protocol.dll" "%OUT%\MscCoop.Protocol.dll" >nul
if errorlevel 1 exit /b 1

echo.
echo SummerLink plugin compiled successfully.
echo Output: %OUT%
endlocal

