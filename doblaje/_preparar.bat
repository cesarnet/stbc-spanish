@echo off
rem Lo llaman los demas .bat: busca Python y, la primera vez, crea .venv con lo necesario.
set "PY=%~dp0.venv\Scripts\python.exe"
if exist "%~dp0.venv\listo.txt" exit /b 0
set "BASE="
py -3 -c "import tkinter" >nul 2>nul && set "BASE=py -3"
if not defined BASE python -c "import tkinter" >nul 2>nul && set "BASE=python"
if not defined BASE (
  echo No encuentro Python 3. Instalalo desde https://www.python.org/downloads/
  echo marcando la casilla "Add python.exe to PATH", y vuelve a abrir este archivo.
  exit /b 1
)
echo Preparando el estudio, solo la primera vez...
%BASE% -m venv "%~dp0.venv" || exit /b 1
"%PY%" -m pip install --disable-pip-version-check -q -r "%~dp0requirements.txt" || (
  echo No se han podido descargar los componentes. Comprueba la conexion a Internet.
  exit /b 1
)
echo ok> "%~dp0.venv\listo.txt"
exit /b 0
