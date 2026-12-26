@echo off
rem Pregunta la carpeta del doblaje y lo mete en el juego.
rem Tambien puedes arrastrar una o varias carpetas encima de este archivo.
setlocal
call "%~dp0_preparar.bat" || goto fin
"%PY%" "%~dp0aplicar.py" %*
:fin
echo.
pause
