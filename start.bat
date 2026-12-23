@echo off
cd /d "%~dp0"
if not exist .env (
  powershell -NoProfile -Command "$s=Get-Content .env.example -Raw; foreach($k in 'JWT_KEY','DB_PASS','MQ_PASS','LIQPAY_KEY'){ $s=$s -replace ('(?m)^'+$k+'=.*'), ($k+'='+[guid]::NewGuid().ToString('N')+[guid]::NewGuid().ToString('N')) }; Set-Content -Path .env -Value $s -Encoding ascii"
  if errorlevel 1 goto failed
)
if not exist inbox mkdir inbox
docker compose up -d --build
if errorlevel 1 goto failed
echo Auth http://localhost:5101/swagger
echo Media http://localhost:5102/swagger
echo Payments http://localhost:5103/swagger
echo Wait for startup, then run tests.bat
pause
exit /b 0
:failed
echo Check Docker Desktop and .env
pause
exit /b 1
