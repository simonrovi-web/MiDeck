# MiDeck

Convierte un teléfono que ya no usas en un panel de botones para tu PC con Windows, al estilo de un Stream Deck. El teléfono solo necesita un navegador: no hay que instalarle ninguna app.

<img src="docs/panel.png" alt="Panel de MiDeck en el teléfono" width="300"> <img src="docs/reposo.png" alt="Modo reposo con reloj y música" width="300">

## Qué hace

- Envía atajos de teclado, escribe textos y ejecuta macros.
- Abre programas, juegos y webs.
- Cada botón puede tener una segunda función al mantenerlo pulsado.
- Controla el volumen, la música y el micrófono del PC.
- Muestra la canción que suena, con su carátula y sus controles.
- En reposo se convierte en un reloj con la música, o muestra un vídeo NDI.
- Puede usarse como ratón táctil y teclado del PC. Está desactivado hasta que añades su botón.
- Puede mostrar la pantalla del PC y manejarla al tocarla. También está desactivado hasta que añades su botón.
- Funciona como mando MIDI para FL Studio, con un puerto virtual como loopMIDI.
- Avisa cuando hay una versión nueva y la instala con un clic. Consulta GitHub una vez al día; se desactiva con `"avisarVersiones": false` en `config.json`.
- Tiene botones temporizador, con aviso en el PC y en el teléfono.
- Muestra vídeo NDI de otro programa o PC, por ejemplo el visualizador de FL Studio.
- Tiene un mezclador con el volumen de cada programa.
- Cambia de página según el programa que estés usando.
- Controla OBS: grabación, stream, escenas y fuentes de audio.
- Muestra la hora y el uso de CPU y RAM.
- Incluye un editor visual para cambiar los botones desde el PC, con copia de seguridad.
- Trae plantillas para FL Studio, Blender, Photoshop, Premiere Pro, DaVinci Resolve y otros programas.
- Tiene seis temas de color.
- Muestra el icono real de cada programa.
- Funciona en segundo plano, con un icono junto al reloj, y puede iniciarse con Windows.

## Requisitos

- Windows 10 u 11. No hay que instalar nada más: se compila con el compilador de C# que ya trae Windows.
- Windows 10 versión 1809 o posterior para ver la canción que suena.
- Un teléfono o tablet con navegador, en la misma red que el PC.
- OBS 28 o posterior, solo si quieres controlarlo.
- El componente NDI, solo para ver vídeo. Viene con FL Studio y con las herramientas gratuitas de [ndi.video](https://ndi.video). MiDeck no lo incluye.

## Empezar

1. Descarga `Instalar-MiDeck.exe` desde [Releases](https://github.com/simonrovi-web/MiDeck/releases/latest) y ábrelo. No necesita permisos de administrador.
2. Pulsa **Instalar**. Si el firewall pregunta, permite solo **redes privadas**.
3. Escanea con el teléfono el código QR de la ventana. Si no puede leerlo, abre la dirección en su navegador y escribe el PIN.

<img src="docs/ventana.png" alt="Ventana de MiDeck con el código QR, la dirección y el PIN" width="427">

Para actualizar, abre el instalador nuevo: conserva tus botones y tu PIN. Para quitarlo, usa **Configuración → Aplicaciones** de Windows.

Si prefieres no instalar nada, descarga `MiDeck.zip`, extráelo en una carpeta fija y abre `MiDeck.exe`.

Puedes cerrar la ventana: MiDeck sigue funcionando. Para salir, haz clic derecho en su icono junto al reloj.

El programa no tiene firma digital, así que Windows puede avisar de que no lo reconoce. Si lo prefieres, compílalo tú mismo.

El [manual en PDF](docs/manual.pdf) lo explica paso a paso, con solución de problemas.

### Compilar desde el código

Descarga o clona el repositorio y ejecuta `Compilar.cmd`. Crea `MiDeck.exe` y un `config.json` con los botones de ejemplo. `CrearInstalador.cmd` crea además `Instalar-MiDeck.exe`.

## Cambiar los botones

Pulsa **Cambiar los botones** en la ventana de MiDeck o abre `http://127.0.0.1:8765/editor` en el PC.

![Editor de MiDeck](docs/editor.png)

## Seguridad

MiDeck puede pulsar teclas y abrir programas en tu PC, así que conviene saber cómo se protege:

- El código QR incluye el PIN: no lo compartas ni lo muestres en un stream.
- El panel pide un PIN de 6 cifras y se bloquea un minuto tras 5 intentos fallidos.
- Solo atiende direcciones de red privada.
- El teléfono solo puede pulsar botones ya configurados. El editor únicamente responde desde el propio PC.
- La conexión es HTTP sin cifrar. Úsalo en tu red de casa, no en redes públicas.

`pin.txt`, `config.json` y `config.respaldo.json` pueden contener datos privados y están excluidos de Git.

## Archivos

| Archivo | Contenido |
| --- | --- |
| `MiDeck.cs` | Programa del PC: ventana, servidor, teclado, audio y conexión con OBS |
| `Instalador.cs` | Instalador y desinstalador |
| `MiDeck.ico` | Icono del programa |
| `index.html` | Panel del teléfono, compatible con navegadores antiguos |
| `editor.html` | Editor visual |
| `iconos.js` | Iconos que comparten el panel y el editor |
| `config.ejemplo.json` | Botones de ejemplo |

NDI® es una marca registrada de Vizrt NDI AB.

## Licencia

[MIT](LICENSE)
