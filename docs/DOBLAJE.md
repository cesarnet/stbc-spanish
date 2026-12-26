# Doblar el juego con tu voz

Con las herramientas de `doblaje/` grabas a los personajes con tu micrófono y metes las voces en tu copia del juego. 

> **¿Solo quieres instalar un doblaje ya hecho?** No necesitas nada de esto: abre el instalador, pulsa **Instalar doblaje…** y elige su `.zip`.

## Qué necesitas

- El juego de Steam instalado. No hace falta tener puesta la traducción.
- [Python 3](https://www.python.org/downloads/). Al instalarlo, marca **Add python.exe to PATH**.
- Unos 3 GB libres en la unidad del juego, para la copia de las voces originales y el banco nuevo.
- Este repositorio completo: **Code → Download ZIP**, y descomprímelo. La carpeta `doblaje` sola no basta.

La primera vez que abras uno de los `.bat` se descargan los componentes (numpy, sounddevice y soundfile) en `doblaje\.venv`.

## 1. Grabar: `1_grabar_voces.bat`

La primera vez te pregunta en qué carpeta guardar las grabaciones. Después la recuerda, y puedes cambiarla con **Cambiar carpeta…**

Elige personaje y micrófono, y graba:

| Tecla | Acción |
|---|---|
| Espacio | Grabar / parar. La toma se guarda sola |
| O | Escuchar la voz original |
| E | Escuchar tu toma |
| → / ← | Frase siguiente / anterior |

- Las frases con el mismo texto se graban una vez y se copian a todas.
- Puedes cerrarlo y seguir otro día.
- Si tu toma dura bastante más que la original, te avisa: en el juego podría pisarse con la siguiente.
- El volumen y los silencios se ajustan después, no hace falta que edites nada.

No hay que grabar un personaje entero: lo que falte sonará en inglés.

## 2. Meterlo en el juego: `2_meter_en_el_juego.bat`

**Cierra el juego antes.** Pregunta la carpeta del doblaje, enseña qué voces ha encontrado y, si aceptas, las mete. También puedes arrastrar una o varias carpetas encima del `.bat`.

Cada vez se parte de las voces originales, así que **lo que hubiera puesto antes se quita**. Para combinar dos doblajes, elige las dos carpetas: si una frase está en ambas, gana la última. Por ejemplo, primero el doblaje con IA de Releases (descomprimido) y encima tu timonel.

## 3. Volver al inglés: `3_volver_al_ingles.bat`

Devuelve las voces originales, que se guardan en `Traduccion_ES\voces` dentro de la carpeta del juego. **No borres `Traduccion_ES` con un doblaje puesto.** También lo hacen los botones **Volver a voces en inglés** y **Desinstalar** del instalador. Si algo falla, «Verificar integridad de los archivos» en Steam también las recupera.

## Compartir un doblaje

Un doblaje es una carpeta con esta forma:

```
MiDoblaje\
  CREWH\            código del personaje
    2067347509.wav  número de la voz en el juego
    2066953521.wav
  COMP\
    ...
```

Comprímela en un `.zip` y compártela: cualquiera puede instalarla con el botón **Instalar doblaje…** del instalador, sin Python. También se admite FLAC, que ocupa mucho menos. Los WAV pueden ser de 16, 24 o 32 bits (PCM), a cualquier frecuencia, en mono o estéreo.

Si algún personaje se oye bajo o alto dentro del juego, añade junto a las carpetas un archivo `volumen.txt` con los decibelios que quieras sumar o restar: `ACOMS = 3`, `CREWH = -1.5`.

- Comparte solo tus grabaciones. **No subas `VO.bnk`, `Quasar_VO.bnk` ni audios extraídos del juego**: son de Ubisoft.
- Pide permiso a quien haya puesto la voz, y a sus padres si es menor.

## Desde la línea de comandos

```sh
python doblaje/aplicar.py "D:\MiDoblaje" "D:\MiTimonel" --juego "D:\...\Star Trek Bridge Crew" --solo CREWH,COMP
python doblaje/aplicar.py --restaurar
```
