@echo off
rem Compila SubtitulosHook.dll y el instalador con el compilador de C# que trae Windows (.NET Framework 4.x).
rem Uso: build.bat "D:\SteamLibrary\steamapps\common\Star Trek Bridge Crew"
setlocal
set JUEGO=%~1
set M=%JUEGO%\stbc_Data\Managed
set CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe
if not exist "%CSC%" set CSC=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\csc.exe
if not exist "%M%\UnityEngine.dll" (echo Uso: build.bat "carpeta del juego"  ^(no encuentro %M%\UnityEngine.dll^) & exit /b 1)
if not exist build mkdir build
rem El puente usa tipos del juego: se compila contra el Assembly-CSharp.dll original
set A=%M%\Assembly-CSharp.dll
if exist "%JUEGO%\Traduccion_ES\subtitulos\Assembly-CSharp.original.dll" set A=%JUEGO%\Traduccion_ES\subtitulos\Assembly-CSharp.original.dll

rem 1) Puente de subtitulos: contra las DLL del propio juego (.NET 2.0 de Unity 5.4)
"%CSC%" /nologo /target:library /nostdlib /noconfig /out:build\SubtitulosHook.dll ^
  /r:"%M%\mscorlib.dll" /r:"%M%\System.dll" /r:"%M%\System.Core.dll" /r:"%M%\UnityEngine.dll" /r:"%M%\UnityEngine.UI.dll" /r:"%A%" ^
  src\SubtitulosHook\SubtitulosHook.cs || exit /b 1

rem 2) Instalador
"%CSC%" /nologo /target:winexe /codepage:65001 /out:build\STBC_Espanol_Instalador.exe ^
  /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Core.dll /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll /r:terceros\Mono.Cecil\Mono.Cecil.dll ^
  /resource:datos\es.tsv,es.tsv /resource:datos\subtitulos.ini,subtitulos.ini /resource:datos\voces_es.tsv,voces_es.tsv ^
  /resource:build\SubtitulosHook.dll,SubtitulosHook.dll /resource:terceros\Mono.Cecil\Mono.Cecil.dll,Mono.Cecil.dll ^
  src\Instalador\*.cs || exit /b 1
echo Listo: build\STBC_Espanol_Instalador.exe
