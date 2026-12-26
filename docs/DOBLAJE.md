# Doblar el juego con tu voz

El estudio de doblaje graba a los personajes con tu micrófono y crea un `.zip`. El instalador mete ese `.zip` en el juego.

> **¿Solo quieres instalar un doblaje ya hecho?** No necesitas nada de esto: abre el instalador, pulsa **Instalar doblaje…** y elige su `.zip`.

## Qué necesitas

- El juego de Steam instalado. No hace falta tener puesta la traducción.
- [Python 3](https://www.python.org/downloads/). Al instalarlo, marca **Add python.exe to PATH**.
- Este repositorio completo: **Code → Download ZIP**, y descomprímelo. La carpeta `doblaje` sola no basta.

La primera vez que abras el estudio se descargan los componentes (numpy, sounddevice y soundfile) en `doblaje\.venv`.

## 1. Graba

Abre `doblaje\Estudio_de_doblaje.bat`. La primera vez te pregunta en qué carpeta guardar las grabaciones. Después la recuerda, y puedes cambiarla con **Cambiar carpeta…**

Elige personaje y micrófono, y graba:

| Tecla | Acción |
|---|---|
| Espacio | Grabar / parar. La toma se guarda sola |
| O | Escuchar la voz original |
| E | Escuchar tu toma |
| Supr | Borrar tu toma de esa frase |
| → / ← | Frase siguiente / anterior |

- No hay que grabar un personaje entero: puedes hacer solo unas frases.
- Las frases con el mismo texto se graban una vez y se copian a todas.
- **Elegir audio…** pone en la frase un audio hecho en otro sitio (WAV, FLAC, MP3 u OGG), en lugar de grabarlo.
- Debajo de la frase aparece el archivo de tu toma. Si pulsas en él, se abre su carpeta.
- Al repetir o borrar una toma, la anterior se guarda en `_borradas`, dentro de tu carpeta de grabaciones.
- Puedes cerrarlo y seguir otro día.
- Si tu toma dura bastante más que la original, te avisa: en el juego podría pisarse con la siguiente.
- El volumen y los silencios se ajustan al instalar, no hace falta que edites nada.

## 2. Crea el .zip

Pulsa **Crear .zip…**. Incluye todo lo que haya grabado en esa carpeta, de todos los personajes.

## 3. Mételo en el juego

Con el juego cerrado, abre el instalador, pulsa **Instalar doblaje…** y elige el `.zip`.

Cada `.zip` cambia **solo las voces que trae**, y las demás se quedan como estén. Así puedes ponerlos uno encima de otro: primero el doblaje con IA de Releases y después el de tu timonel.

¿No te convence cómo ha quedado el tuyo? Vuelve a instalar el de la IA y recuperas sus voces. Para empezar de cero, pulsa antes **Volver a voces en inglés**.

Las voces originales se guardan en `Traduccion_ES\voces`, dentro de la carpeta del juego. No borres esa carpeta mientras tengas un doblaje puesto.

## Compartir un doblaje

Comparte el `.zip`: cualquiera puede instalarlo, sin Python. Por dentro tiene esta forma, por si lo quieres hacer con otro programa:

```
CREWH/              código del personaje
  2067347509.flac   número de la voz en el juego
  2066953521.flac
COMP/
  ...
volumen.txt         opcional
```

Se admiten FLAC y WAV (PCM de 16, 24 o 32 bits), a cualquier frecuencia, en mono o estéreo.

Si algún personaje se oye bajo o alto dentro del juego, añade `volumen.txt` a la carpeta de grabaciones con los decibelios que quieras sumar o restar: `ACOMS = 3`, `CREWH = -1.5`.

- Comparte solo tus grabaciones. **No subas `VO.bnk`, `Quasar_VO.bnk` ni audios extraídos del juego**: son de Ubisoft.
- Pide permiso a quien haya puesto la voz, y a sus padres si es menor.

## Desde la línea de comandos

`aplicar.py` hace lo mismo que el instalador, pero con carpetas de audios sin comprimir. Siempre empieza de cero; si una voz está en varias carpetas, gana la última:

```sh
python doblaje/aplicar.py "D:\DoblajeIA" "D:\MiTimonel" --juego "D:\...\Star Trek Bridge Crew"
python doblaje/aplicar.py --restaurar
```
