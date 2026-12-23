@echo off
cd /d "%~dp0"
docker compose --profile test run --rm tests
set result=%errorlevel%
pause
exit /b %result%
