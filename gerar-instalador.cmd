@echo off
cd /d "%~dp0"
echo Gerando o instalador do BLACK HOLE...
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build.ps1" > "%~dp0build.log" 2>&1
type "%~dp0build.log"
echo.
echo Fim. Pode fechar esta janela.
pause
