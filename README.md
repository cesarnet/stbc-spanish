# Star Trek: Bridge Crew en español

Traducción **no oficial** al español de *Star Trek: Bridge Crew* (versión de Steam para PC), con **subtítulos en español para las voces** y un **doblaje opcional en castellano** generado con IA.

- Menús, interfaz, misiones, tutoriales y textos del juego: **5.611 textos** traducidos.
- Subtítulos de los diálogos y de las respuestas de la tripulación (2.519 frases sin texto en el juego, transcritas y traducidas), en realidad virtual y en pantalla, con la duración real de cada voz.
- Doblaje opcional: 4.330 voces sintéticas en castellano, en una descarga aparte.
- Instalador que parchea **tu propia copia** del juego y la deja como estaba al desinstalar.
- Este repositorio no contiene ningún archivo del juego.

> Hecho por **César Sandín** con la ayuda de **Claude** (Anthropic). La única descarga oficial está en este repositorio: https://github.com/cesarnet/stbc-spanish/releases
> Si te la encuentras en otro sitio, puede estar modificada.

## Por qué existe

Lo hice para que mi hijo pudiera jugarlo en español, y ya que estaba, para que lo disfrute cualquiera que se haya quedado sin jugarlo por el idioma.

No lo hice solo: la traducción, el análisis del juego, el sistema de subtítulos y el instalador los hizo **Claude**, el asistente de IA de Anthropic, conmigo dirigiendo, probando cada versión en las gafas y decidiendo los ajustes. Cómo se hizo, con todos los detalles: [docs/COMO_SE_HIZO.md](docs/COMO_SE_HIZO.md).

---

## Instalación

> El juego ya no se vende en Steam. Necesitas tenerlo en tu biblioteca o activar una clave.

1. Ten el juego instalado desde Steam y **cerrado**.
2. Descarga `STBC_Espanol_Instalador.exe` desde [Releases](https://github.com/cesarnet/stbc-spanish/releases).
3. Ejecútalo. Detecta solo la carpeta del juego. Si no la encuentra, pulsa **Buscar…** y elige la carpeta `Star Trek Bridge Crew`.
4. Deja marcadas las casillas de textos y/o subtítulos y pulsa **Instalar**.
5. Abre el juego. Los textos ya salen en español con el idioma en inglés, que es el que viene por defecto.

### Doblaje (opcional)

1. Descarga también `STBC_Doblaje_ES_v1.0.zip` (unos 490 MB) desde [Releases](https://github.com/cesarnet/stbc-spanish/releases). **No lo descomprimas.**
2. En el instalador, pulsa **Instalar doblaje…** y elige ese archivo. Tarda uno o dos minutos y necesita unos 3 GB libres en la unidad del juego.
3. Para quitarlo, pulsa **Volver a voces en inglés**.

Son voces sintéticas: no se ha clonado la de ningún actor. La interpretación es más plana que la original. Los gritos y los vítores se quedan como en el juego.

### Desinstalar

Vuelve a abrir el instalador y pulsa **Desinstalar**: quita los textos, los subtítulos y el doblaje, y restaura los archivos originales. También puedes usar «Verificar integridad de los archivos» en Steam.

Mientras haya algo instalado, no borres la carpeta `Traduccion_ES` que aparece dentro del juego: guarda las copias de los archivos originales en inglés. Después de desinstalar ya puedes borrarla.

### «Windows protegió su PC» (SmartScreen)

Es normal. Windows avisa de cualquier programa descargado que no tenga firma digital de pago y que todavía haya descargado poca gente. No significa que tenga virus.

1. Pulsa **Más información**.
2. Pulsa **Ejecutar de todas formas**.

Si prefieres comprobarlo antes:

- Compara el SHA-256 con el que figura en las notas de la versión, en Releases. En PowerShell: `Get-FileHash .\STBC_Espanol_Instalador.exe`
- Pásalo por [VirusTotal](https://www.virustotal.com/).
- O compílalo tú mismo desde este código (ver más abajo).

### Si Steam actualiza el juego

Una actualización puede sobrescribir los archivos traducidos y el juego volvería a salir en inglés. Vuelve a ejecutar el instalador. Si la actualización cambia el código del juego, el instalador te avisará de que la versión es distinta a la probada.

## Uso

- **F8** oculta o muestra los subtítulos.
- Los subtítulos se ajustan editando `Traduccion_ES\subtitulos\subtitulos.ini` dentro de la carpeta del juego, o con el botón **Ajustes de subtítulos…** del instalador: altura, distancia, tamaño de letra, velocidad… Ver [docs/AJUSTES.md](docs/AJUSTES.md).

## Pon tu propia voz

La carpeta [`doblaje/`](doblaje) trae un estudio para doblar a los personajes con tu micrófono:

1. Abre `Estudio_de_doblaje.bat`, elige personaje y graba frase a frase. Puedes hacer solo unas pocas.
2. Pulsa **Crear .zip…**.
3. En el instalador, pulsa **Instalar doblaje…** y elige ese `.zip`.

Cada `.zip` cambia solo las voces que trae. Si ya tienes puesto el doblaje con IA, el tuyo va encima; para quitarlo, vuelve a instalar el de la IA.

El estudio necesita Python 3. Guía completa: [docs/DOBLAJE.md](docs/DOBLAJE.md).

## Problemas conocidos

- Sin el doblaje, las voces siguen en inglés.
- El doblaje con IA tiene poca carga dramática en algunas escenas.
- Las conversaciones de fondo del puente no se subtitulan por defecto. Se activan con `CharlaDeFondo = true`.
- Algún texto puede quedar un poco largo en ciertos paneles. Si ves alguno cortado, abre un *issue* con una captura.
- Solo está probado con la versión actual de Steam. La de Oculus/Meta Store y la de PlayStation no están soportadas.

## Compilar desde el código

Necesitas el juego instalado, porque el puente de subtítulos se compila contra las DLL del propio juego, que no se incluyen aquí.

**Windows**, sin instalar nada (usa el compilador de C# que trae .NET Framework 4):

```bat
build.bat "D:\SteamLibrary\steamapps\common\Star Trek Bridge Crew"
```

**Linux/macOS** con Mono (`mono-mcs`, `mono-devel`):

```sh
./build.sh "/ruta/a/Star Trek Bridge Crew"
```

El resultado queda en `build/STBC_Espanol_Instalador.exe`.

Si publicas una versión modificada, conserva la autoría y las licencias, e indica que no es la oficial.

Para revisar la traducción después de editarla:

```sh
python herramientas/validar_traduccion.py "<juego>/Traduccion_ES/english_original.txt"
```

Cómo funciona por dentro: [docs/COMO_SE_HIZO.md](docs/COMO_SE_HIZO.md).

## Estructura

```
datos/es.tsv                 Traducción: ID <tab> texto en español
datos/subtitulos.ini         Ajustes por defecto de los subtítulos
datos/voces_es.tsv           Respuestas de la tripulación: mediaID <tab> línea <tab> texto
src/Instalador/              Instalador WinForms (.NET 4), parcheo con Mono.Cecil y doblaje
src/SubtitulosHook/          DLL que corre dentro del juego y pinta los subtítulos
terceros/Mono.Cecil/         Mono.Cecil 0.10.4 (MIT)
doblaje/                     Estudio de grabación (Python)
herramientas/                Validador, extracción y transcripción de voces, bancos de Wwise
```

## Licencias

- Código: [MIT](LICENSE).
- Traducción (`datos/`) y doblaje: [CC BY-NC-SA 4.0](LICENCIA-TRADUCCION.md). Puedes compartirla citando la autoría, sin uso comercial y con la misma licencia.
- Mono.Cecil: MIT, © Jb Evain.

*Star Trek: Bridge Crew* es de Ubisoft. *Star Trek* y sus marcas relacionadas pertenecen a CBS Studios Inc. Este proyecto no está afiliado ni respaldado por Ubisoft, Red Storm Entertainment, CBS ni Paramount. Hace falta una copia legal del juego.
