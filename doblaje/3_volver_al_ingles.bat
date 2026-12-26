@echo off
rem Devuelve las voces originales del juego.
setlocal
call "%~dp0_preparar.bat" || goto fin
"%PY%" "%~dp0aplicar.py" --restaurar
:fin
echo.
pause
