@echo off
rem Abre el estudio de grabacion.
setlocal
call "%~dp0_preparar.bat" || goto fallo
"%PY%" "%~dp0estudio.py" || goto fallo
exit /b 0
:fallo
echo.
pause
