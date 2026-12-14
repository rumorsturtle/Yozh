@echo off
cd /d "%~dp0"
copy /b Yozh-0.3.1-ready.zip.001 + Yozh-0.3.1-ready.zip.002 + Yozh-0.3.1-ready.zip.003 Yozh-0.3.1-ready.zip
if errorlevel 1 (
  echo Failed to join the parts. Make sure all three files are in this folder.
  pause
  exit /b 1
)
echo.
echo SHA-256 of the joined file (compare with the first line of SHA256SUMS.txt):
certutil -hashfile Yozh-0.3.1-ready.zip SHA256
echo.
echo DONE: Yozh-0.3.1-ready.zip
pause
