@echo off
cd /d "%~dp0"
start "" cmd /c "timeout /t 10 >nul & start http://localhost:5064"
dotnet run
