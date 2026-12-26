# Ajustes de los subtítulos

Archivo: `<carpeta del juego>\Traduccion_ES\subtitulos\subtitulos.ini`. Se abre con el Bloc de notas o con el botón **Ajustes de subtítulos…** del instalador. Los cambios se aplican la próxima vez que abras el juego. Usa punto para los decimales: `-0.2`, no `-0,2`.

| Clave | Por defecto | Qué hace |
|---|---|---|
| `Activado` | `true` | `false` desactiva los subtítulos sin desinstalar. **F8** los oculta o muestra durante la partida. |
| `SoloLineasDeDialogo` | `true` | Solo subtitula los diálogos, no otros sonidos con texto asociado. |
| `TamanoLetra` | `34` | Tamaño de la letra. |
| `DistanciaVR` | `1.6` | Distancia del panel a tus ojos en RV, en metros. |
| `AlturaVR` | `-0.2` | Altura respecto a la mirada, en metros. Negativo = más abajo. Si tapa algo, bájalo (`-0.3`); si queda muy bajo, súbelo (`-0.1`). |
| `AnchoVR` | `1.3` | Ancho del panel en RV, en metros. |
| `DuracionSegunVoz` | `true` | El subtítulo dura lo que la frase en inglés. |
| `CaracteresPorSegundoVoz` | `17` | Velocidad estimada de la voz. Si el subtítulo **tarda en irse**, súbelo (`19`); si **se va antes** de que acabe la frase, bájalo (`15`). |
| `SegundosExtra` | `0.8` | Margen que se añade al final de cada frase. |
| `DuracionReal` | `true` | Usa el aviso de Wwise para saber qué grabación suena y cuánto dura. Es lo que permite subtitular las respuestas de la tripulación. |
| `CharlaDeFondo` | `false` | Subtitula también las conversaciones de fondo del puente. |
| `SubtitulosSimultaneos` | `1` | Cuántas frases se muestran a la vez. Con `1`, cada frase nueva sustituye a la anterior. |
| `SegundosMinimos` | `4` | Solo si `DuracionSegunVoz = false`: duración mínima. |
| `CaracteresPorSegundo` | `10` | Solo si `DuracionSegunVoz = false`: velocidad de lectura. |
| `RegistrarEventos` | `false` | `true` escribe `subtitulos.log` con cada voz que suena. Sirve para depurar o para averiguar códigos de personaje. |

## Nombres de los personajes

En la sección `[Hablantes]` puedes hacer que aparezca quién habla delante del subtítulo:

```ini
[Hablantes]
SFADM = Ordenador
```

Para descubrir los códigos, activa `RegistrarEventos = true`, juega un rato y mira `subtitulos.log`: el código es la parte del nombre del evento que va justo antes de `_DRY_` o `_FUTZ_` (en `Play_VO_TUTO_INTRO_001_03SFADM_DRY_4936`, sin el número inicial: `SFADM`).
