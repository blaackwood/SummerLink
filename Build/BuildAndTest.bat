@echo off
setlocal
set ROOT=%~dp0..
set CSC=C:\Windows\Microsoft.NET\Framework64\v3.5\csc.exe

if not exist "%CSC%" (
  echo .NET Framework 3.5 C# compiler not found.
  exit /b 1
)

if not exist "%ROOT%\Build" mkdir "%ROOT%\Build"

"%CSC%" /nologo /target:library /out:"%ROOT%\Build\MscCoop.Protocol.dll" ^
  "%ROOT%\Shared\Protocol\ProtocolFrame.cs" ^
  "%ROOT%\Shared\Protocol\FrameCodec.cs" ^
  "%ROOT%\Shared\Protocol\PlayerStatePayload.cs" ^
  "%ROOT%\Shared\Protocol\WorldSyncPayloads.cs" ^
  "%ROOT%\Shared\Protocol\EntityRegistryPrimitives.cs" ^
  "%ROOT%\Shared\Protocol\EntityAuthorityLeaseStore.cs" ^
  "%ROOT%\Shared\Protocol\ProtocolMessages.cs"
if errorlevel 1 exit /b 1

"%CSC%" /nologo /target:exe /out:"%ROOT%\Build\ProtocolSmokeTests.exe" ^
  /reference:"%ROOT%\Build\MscCoop.Protocol.dll" ^
  "%ROOT%\Tests\ProtocolSmokeTests.cs"
if errorlevel 1 exit /b 1

"%ROOT%\Build\ProtocolSmokeTests.exe"
if errorlevel 1 exit /b 1

"%CSC%" /nologo /target:exe /out:"%ROOT%\Build\LauncherBridgeSmokeTests.exe" ^
  "%ROOT%\Plugin\LauncherBridge.cs" ^
  "%ROOT%\Tests\LauncherBridgeSmokeTests.cs"
if errorlevel 1 exit /b 1

"%ROOT%\Build\LauncherBridgeSmokeTests.exe"
if errorlevel 1 exit /b 1

echo.
echo Protocol build and smoke tests completed.
endlocal
