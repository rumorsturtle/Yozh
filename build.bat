@echo off
cd /d "%~dp0"
where dotnet >nul 2>nul
if errorlevel 1 (
  echo .NET SDK 8 not found. Install it: winget install Microsoft.DotNet.SDK.8
  echo Then close this window and run build.bat again.
  pause
  exit /b 1
)
dotnet publish Yozh.csproj -c Release -r win-x64 --self-contained true -o publish
if errorlevel 1 (
  echo.
  echo BUILD FAILED. Copy the error text above and send it.
  pause
  exit /b 1
)
echo.
echo DONE: publish\Yozh.exe
pause
