# Cómo se hizo

Notas técnicas de cómo están hechas la traducción y los subtítulos, incluidos los caminos que no funcionaron.

## 1. El juego por dentro

- **Unity 5.4.4** con **Mono** (perfil .NET 3.5 / CLR 2.0), 64 bits, OpenVR. El audio va con **Wwise**.
- Los textos no están empaquetados en los *assets*. Están en ficheros de texto plano:
  `stbc_Data/StreamingAssets/Localization/english.txt` (y `englishus.txt`, idéntico), `french.txt` y `german.txt`.
- Formato: una entrada por línea, `ID<TAB>clave<TAB>texto`, CRLF, UTF-8 sin BOM. Son 5.611 entradas con 5.242 textos distintos.
- En los diálogos, la clave empieza por `(` y es la indicación de interpretación para el actor de doblaje. Así se distinguen los diálogos de los textos de interfaz.
- Las voces están en bancos de Wwise (`Audio/GeneratedSoundBanks/Windows/English(US)/VO.bnk`, `Quasar_VO.bnk`). Junto a cada banco hay un `.txt` que asocia el ID numérico de cada evento con su nombre.
  Los nombres son del tipo `Play_VO_TUTO_INTRO_001_03SFADM_DRY_4936`: el número final es el **ID de la línea en `english.txt`** y lo que va antes de `_DRY_`/`_FUTZ_` es el **código del personaje** (`SFADM` = ordenador de la Flota). Esa coincidencia es la que hace posibles los subtítulos.

## 2. La traducción

El juego lee el fichero del idioma seleccionado, así que basta con sustituir el contenido de `english.txt` manteniendo los IDs y las claves. Se usa el slot del inglés (y no el de francés o alemán) para que las voces sigan en inglés.

1. Se extrajeron los 5.242 textos únicos a JSON y se repartieron en 25 lotes.
2. Se tradujeron por lotes, con un glosario fijo para la terminología de Star Trek: *Captain* → Capitán, *Helm* → Timón, *Tactical* → Táctico, *Engineering* → Ingeniería, *warp* → curvatura, *impulse* → impulso, *shields* → escudos, *phasers* → fáseres, *Bird-of-Prey* → Ave de Presa…
3. Cada lote pasó un validador (ahora `herramientas/validar_traduccion.py`). Comprueba que se conservan los marcadores `{0}`, `{1}`…, los saltos `\n` y las etiquetas de formato `<color=…>`, `<b>`… Un marcador perdido puede romper un panel o hacer que el juego falle.
4. Se fusionó en el formato original (mismo orden, CRLF, sin BOM). Las líneas vacías se rellenan con el inglés.

El instalador lleva la traducción como `ID<TAB>texto` (`datos/es.tsv`), **sin la columna en inglés**. Al instalar, lee tu `english.txt`, sustituye el texto de cada ID conocido y deja intacto lo demás. Así no se redistribuyen los textos de Ubisoft y, si una actualización añade líneas, se quedan en inglés en vez de romperse.

## 3. Los subtítulos

### Lo que no funcionó

1. **BepInEx 5 + Harmony**, el método habitual para modificar juegos de Unity. El plugin cargaba y Harmony decía haber parcheado los métodos de Wwise, pero nunca se llamaban los parches.
   Tras mucho diagnóstico apareció la causa: este juego carga su código en un **segundo AppDomain** («Unity Child Domain»). BepInEx y Harmony trabajaban sobre una copia de `Assembly-CSharp.dll` que el juego no usa. Por eso los objetos del plugin además desaparecían al cambiar de escena.
2. **Un *preloader patcher* de BepInEx**, que modifica la DLL en memoria antes de que cargue. Falló por lo mismo: el dominio hijo vuelve a cargar la DLL desde el disco.

### Lo que sí funcionó: parche estático con Mono.Cecil

Si el juego carga la DLL desde el disco, se modifica la DLL **en el disco**.

1. La clase que envuelve Wwise (`AkSoundEngine`) está ofuscada (`EHGCBBNIJLI`). Se localiza **por su estructura**, no por su nombre: es la que tiene varias sobrecargas estáticas de `PostEvent` cuyo primer parámetro es `string` o `uint` (nombre o ID del evento). Así el parche resiste que el nombre ofuscado cambie en otra compilación.
2. Con [Mono.Cecil](https://github.com/jbevain/cecil) se inserta al principio de cada una de las 12 sobrecargas:
   ```
   ldarg.0
   call void SubtitulosHook.SubHook::Str(string)   // o ::Id(uint32)
   ```
   Es decir, «antes de reproducir cualquier sonido, avisa a `SubHook` de cuál es». El resto del método queda igual.
3. `SubtitulosHook.dll` se copia a `stbc_Data/Managed`. Al estar en la misma carpeta que el juego, se carga **en el mismo dominio** que él, que era el problema de los intentos anteriores.
4. Para comprobar el parche se comparan las dos DLL: mismos 6.811 tipos y 272.167 métodos, y solo cambian los 12 `PostEvent`.

### Qué hace `SubtitulosHook`

- Al arrancar lee los `.txt` de los bancos de Wwise (ID → nombre de evento), extrae de cada nombre el ID de la línea y el personaje, y carga el texto en español de `english.txt`.
- Cuando llega un evento de voz con texto, lo muestra en un panel de uGUI. En realidad virtual es un canvas *WorldSpace* que sigue a la cámara con suavizado. Sin gafas, se superpone en pantalla.
- **Duración**: Wwise no dice cuándo acaba una voz, así que se estima a partir del texto **en inglés** (que es lo que se oye): `caracteres / 17 + 0,8 s`. Los 17 caracteres por segundo se calibraron con el registro de tiempos del tutorial. Así el subtítulo se va cuando termina la frase y no tapa los paneles que hay que tocar.
- Un subtítulo cada vez: el nuevo reemplaza al anterior.
- La configuración se lee de `subtitulos.ini` y F8 oculta o muestra el panel.
- Está compilado contra las DLL del propio juego (`-nostdlib`, mscorlib 2.0 de Unity) y en C# 5, para no depender de nada que no esté en el runtime de Unity 5.4.

### Las respuestas de la tripulación

Las respuestas de la IA («Sí, capitán», «Escaneando objetivo»…) no tienen texto en el juego. Además, se lanzan como eventos aleatorios (`Play_AI_CREWH_YESN_RND`) en los que Wwise elige una de varias grabaciones, así que el nombre del evento no basta para saber qué frase suena.

1. **Extracción.** Las voces están dentro de `VO.bnk` y `Quasar_VO.bnk` como PCM sin comprimir. `herramientas/extraer_y_transcribir.py` las saca a WAV usando el índice del banco (`DIDX`) y `SoundbanksInfo.xml`, que da el nombre original de cada audio y, con él, el personaje y el ID de línea.
2. **Transcripción.** Las 2.519 frases sin texto (unas 2 horas de audio) se transcribieron con Whisper `large-v3` en GPU, con un pequeño glosario de Star Trek como contexto inicial. Tardó unos 17 minutos en una RTX 5070.
3. **Revisión y traducción.** Las 2.161 frases distintas se tradujeron revisando los errores típicos del reconocimiento («Sync Bay» y «Zig-Pay» eran *sickbay*, «Gravitic Minds» eran minas gravíticas…). El resultado es `datos/voces_es.tsv`: mediaID, línea y texto en español. No incluye ni el audio ni el texto en inglés.
4. **Saber qué grabación suena.** Se pide a Wwise el aviso `AK_Duration`, que informa del `mediaID` del audio concreto y de su duración real. El parche añade dos enganches:
   - en las 4 sobrecargas simples de `PostEvent`, `Wwise.Redir*` relanza la llamada con ese aviso;
   - en las 8 completas, `Wwise.Env*` envuelve el callback del juego y añade el aviso, sin tocar el cookie y reenviando solo los avisos que el juego pidió.

   Así también se sabe cuánto dura cada voz y ya no hace falta estimarlo por el número de letras.

`herramientas/bancos_wwise.py` lee y reconstruye los bancos de voces. Sin cambios genera un banco idéntico byte a byte. Es la base de las herramientas de doblaje: ver [DOBLAJE.md](DOBLAJE.md).

### El doblaje con IA

1. **Reparto.** Cada uno de los 35 personajes recibió sexo, edad y carácter escuchando las voces originales.
2. **Timbres.** Qwen3-TTS (VoiceDesign) inventa una voz para cada personaje a partir de una descripción. No se clona a ningún actor.
3. **Frases.** Chatterbox Multilingual, con su ajuste para español de España, dice la frase con una voz castellana neutra. Después su conversor de voz le pone el timbre del personaje. A los klingon se les baja el tono tres semitonos, y las comunicaciones llevan un filtro de radio.
4. **Revisión.** Whisper transcribe cada audio y se compara con el texto. Los dudosos se generan de nuevo y se queda la mejor toma.
5. **Montaje.** Se recortan los silencios, se iguala la sonoridad a la de la voz original (ITU-R BS.1770, con limitador) y se reconstruyen los bancos de Wwise (`src/Instalador/Doblaje.cs` o `doblaje/aplicar.py`), cambiando el audio, el índice y los tamaños que guarda cada sonido.

Las onomatopeyas y los vítores conservan el audio original.

## 4. El instalador

Un solo `.exe` de WinForms para .NET Framework 4, que viene con Windows 10 y 11. Lleva incrustados la traducción, el hook, el `.ini` por defecto y Mono.Cecil (que se carga desde los recursos con `AssemblyResolve`).

- Busca el juego en el registro de Steam, en `libraryfolders.vdf` y en las rutas `X:\SteamLibrary` típicas.
- **Antes de tocar nada** hace copia de `english.txt` y de `Assembly-CSharp.dll` en `Traduccion_ES/`, y comprueba el SHA-256 de la DLL contra la versión probada.
- Se niega a instalar si detecta archivos ya modificados sin copia de seguridad, para no tomar como original algo parcheado. También avisa si el juego está abierto.
- Al desinstalar restaura las copias y borra el hook. Las pruebas comparan los hashes y confirman que el juego queda idéntico byte a byte al de Steam.
- Modo consola para pruebas: `STBC_Espanol_Instalador.exe --instalar|--desinstalar|--quitar-doblaje "<carpeta del juego>"` y `--doblar "<carpeta del juego>" "<doblaje.zip>"`.

## 5. Herramientas

- Mono (`mcs`) en Linux para compilar. El `build.bat` usa el `csc.exe` de .NET Framework, que trae Windows.
- Mono.Cecil 0.10.4.
- Python para extraer, validar y fusionar la traducción.
- **Claude** (Anthropic) hizo el grueso del trabajo: el análisis del juego, la traducción de los 5.242 textos, el código del hook y del instalador, y las pruebas automáticas. César Sandín lo dirigió, lo probó en el juego real con las gafas y decidió los ajustes (altura del panel, duración de los subtítulos, uno cada vez…).

## 6. Ideas para más adelante

- Doblaje con texto a voz: ya hay texto en español para todas las voces y una herramienta que reconstruye los bancos de Wwise. Falta generar el audio y probarlo.
- Rellenar `[Hablantes]` con el nombre de cada personaje.
