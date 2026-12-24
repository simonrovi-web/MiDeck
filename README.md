# MiDeck

Convierte un teléfono que ya no usas en un panel de botones para tu PC con Windows, al estilo de un Stream Deck. El teléfono solo necesita un navegador: no hay que instalarle ninguna app.

<img src="docs/panel.png" alt="Panel de MiDeck en el teléfono" width="300">

## Qué hace

- Envía atajos de teclado, escribe textos y ejecuta macros.
- Abre programas, juegos y webs.
- Controla el volumen, la música y el micrófono del PC.
- Controla OBS: grabación, stream, escenas y fuentes de audio.
- Muestra la hora y el uso de CPU y RAM.
- Incluye un editor visual para cambiar los botones desde el PC.

## Requisitos

- Windows 10 u 11. No hay que instalar nada más: se compila con el compilador de C# que ya trae Windows.
- Un teléfono o tablet con navegador, en la misma red que el PC.
- OBS 28 o posterior, solo si quieres controlarlo.

## Empezar

1. Descarga `MiDeck.zip` desde [Releases](https://github.com/simonrovi-web/MiDeck/releases/latest) y extráelo.
2. Abre `MiDeck.exe`. Si el firewall pregunta, permite solo **redes privadas**.
3. En el teléfono, abre la dirección que aparece en la ventana y escribe el PIN.

El programa no tiene firma digital, así que Windows puede avisar de que no lo reconoce. Si lo prefieres, compílalo tú mismo.

El [manual en PDF](docs/manual.pdf) lo explica paso a paso, con solución de problemas.

### Compilar desde el código

Descarga o clona el repositorio y ejecuta `Compilar.cmd`. Crea `MiDeck.exe` y un `config.json` con los botones de ejemplo.

## Cambiar los botones

Pulsa **E** en la ventana de MiDeck o abre `http://127.0.0.1:8765/editor` en el PC.

![Editor de MiDeck](docs/editor.png)

## Seguridad

MiDeck puede pulsar teclas y abrir programas en tu PC, así que conviene saber cómo se protege:

- El panel pide un PIN de 6 cifras y se bloquea un minuto tras 5 intentos fallidos.
- Solo atiende direcciones de red privada.
- El teléfono solo puede pulsar botones ya configurados. El editor únicamente responde desde el propio PC.
- La conexión es HTTP sin cifrar. Úsalo en tu red de casa, no en redes públicas.

`pin.txt`, `config.json` y `config.respaldo.json` pueden contener datos privados y están excluidos de Git.

## Archivos

| Archivo | Contenido |
| --- | --- |
| `MiDeck.cs` | Programa del PC: servidor, teclado, audio y conexión con OBS |
| `index.html` | Panel del teléfono, compatible con navegadores antiguos |
| `editor.html` | Editor visual |
| `iconos.js` | Iconos que comparten el panel y el editor |
| `config.ejemplo.json` | Botones de ejemplo |

## Licencia

[MIT](LICENSE)
