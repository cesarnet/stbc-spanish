#!/bin/sh
# Compila SubtitulosHook.dll y el instalador con Mono (Linux/macOS).
# Uso: ./build.sh "/ruta/a/Star Trek Bridge Crew"
set -e
JUEGO="$1"
M="$JUEGO/stbc_Data/Managed"
[ -f "$M/UnityEngine.dll" ] || { echo "Uso: $0 <carpeta del juego>  (no encuentro $M/UnityEngine.dll)"; exit 1; }
mkdir -p build
# El puente usa tipos del juego: se compila contra el Assembly-CSharp.dll original (el de la copia de seguridad si ya está instalado)
A="$M/Assembly-CSharp.dll"
[ -f "$JUEGO/Traduccion_ES/subtitulos/Assembly-CSharp.original.dll" ] && A="$JUEGO/Traduccion_ES/subtitulos/Assembly-CSharp.original.dll"
# 1) Puente de subtítulos: se compila contra las DLL del propio juego (.NET 2.0 de Unity 5.4)
mcs -langversion:5 -target:library -nostdlib -noconfig -out:build/SubtitulosHook.dll \
  -r:"$M/mscorlib.dll" -r:"$M/System.dll" -r:"$M/System.Core.dll" -r:"$M/UnityEngine.dll" -r:"$M/UnityEngine.UI.dll" -r:"$A" \
  src/SubtitulosHook/SubtitulosHook.cs
# 2) Instalador (.NET Framework 4.x, incluido en Windows 10/11)
mcs -langversion:5 -sdk:4.5 -target:winexe -codepage:utf8 -out:build/STBC_Espanol_Instalador.exe \
  -r:System.Windows.Forms.dll -r:System.Drawing.dll -r:System.Core.dll -r:System.IO.Compression.dll -r:System.IO.Compression.FileSystem.dll -r:terceros/Mono.Cecil/Mono.Cecil.dll \
  -resource:datos/es.tsv,es.tsv -resource:datos/subtitulos.ini,subtitulos.ini -resource:datos/voces_es.tsv,voces_es.tsv \
  -resource:build/SubtitulosHook.dll,SubtitulosHook.dll -resource:terceros/Mono.Cecil/Mono.Cecil.dll,Mono.Cecil.dll \
  src/Instalador/*.cs
echo "Listo: build/STBC_Espanol_Instalador.exe"
