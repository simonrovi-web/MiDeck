# MiDeck

Convierte un teléfono que ya no usas en un panel de botones para tu PC con Windows, al estilo de un Stream Deck. El teléfono solo necesita un navegador: no hay que instalarle ninguna app.

<img src="docs/panel.png" alt="Panel de MiDeck en el teléfono" width="300"> <img src="docs/reposo.png" alt="Modo reposo con reloj y música" width="300">

## Qué hace

- Envía atajos de teclado, escribe textos y ejecuta macros, que también se pueden grabar tecleando los pasos. Una macro puede preparar un directo entero: esperar a OBS, encender el micrófono, cambiar de escena o de cámara y empezar a grabar.
- Abre programas, juegos y webs.
- Cada botón puede tener una segunda función al mantenerlo pulsado.
- Controla el volumen, la música y el micrófono del PC.
- Muestra la canción que suena, con su carátula y sus controles.
- En reposo se convierte en un reloj con la música, o muestra un vídeo NDI.
- Puede usarse como ratón táctil y teclado del PC, con gestos de dos y tres dedos, zoom, botón central y atajos. Está desactivado hasta que añades su botón.
- Puede mostrar la pantalla del PC y manejarla al tocarla. También está desactivado hasta que añades su botón.
- Funciona como mando MIDI para FL Studio, con un puerto virtual como loopMIDI.
- Avisa cuando hay una versión nueva y la instala con un clic. Consulta GitHub una vez al día; se desactiva con `"avisarVersiones": false` en `config.json`.
- Tiene botones que muestran información: procesador, memoria, gráfica NVIDIA, disco libre, días hasta una fecha y clima.
- Tiene botones temporizador, con aviso en el PC y en el teléfono.
- Muestra vídeo NDI de otro programa o PC, por ejemplo el visualizador de FL Studio.
- Tiene un mezclador con el volumen de cada programa.
- Cambia de página según el programa que estés usando.
- Agrupa botones en carpetas.
- Funciona con varios teléfonos a la vez, cada uno con las páginas que elijas.
- Controla un mezclador ATEM de Blackmagic por la red: programa, previo, CUT, AUTO, palanca de transición, rótulos, macros y salida auxiliar, sonido e imagen dentro de imagen. Al conectarlo, sus cámaras salen solas en el teléfono.
- Cambia de altavoces, ajusta el brillo del monitor y cierra programas bloqueados.
- Lleva contadores que OBS puede mostrar en pantalla.
- Al conectar OBS, muestra sola una página con tus escenas y fuentes de sonido, que cambia cuando las cambias en OBS.
- Escribe los rótulos de OBS desde el teléfono, reproduce sus vídeos, enciende filtros, muestra un elemento unos segundos y guarda capturas.
- Marca momentos mientras grabas o emites: apunta el minuto en un archivo de texto junto al vídeo.
- Mantiene encendida la pantalla del teléfono mientras el panel está a la vista.
- Se convierte en un mando de juegos con dos joysticks, que en el PC funciona como teclado y ratón, con velocidad, suavidad y sensibilidad ajustables. Tiene volante y puntería con el movimiento del teléfono, botones que se mueven y agrandan, círculo de armas y mandos preparados que se abren solos con cada juego.
- Con el controlador ViGEmBus, que es opcional y se instala aparte, Windows lo ve como un mando de Xbox.
- Ocupa toda la pantalla sin la barra de dirección, y se puede bloquear para no salir por error.
- Controla el avance de YouTube, Spotify y otros: va a cualquier punto, repite un tramo y para sola cuando tú digas.
- Busca en YouTube desde el teléfono, abre en el PC el vídeo que elijas y guarda favoritos y una lista de reproducción.
- Muestra el chat de Twitch en el teléfono, sin iniciar sesión y solo para leer.
- Reproduce sonidos en el PC (MP3, WAV, M4A, OGG y otros), cada uno con su volumen.
- Muestra notas en el teléfono: un guion que avanza solo o una lista de tareas para marcar.
- Ejecuta acciones automáticas al abrir o cerrar un programa, a una hora, o cuando OBS empieza a grabar, termina el directo o cambia de escena, o al poner una cámara al aire en el ATEM.
- Prepara una escena de OBS con un toque y la emite con otro.
- Comprueba antes de emitir el micrófono, la escena, el espacio libre, internet, los teléfonos conectados y el ATEM.
- Da a cada teléfono una función: camarógrafo, sonido o producción, dirección o presentador. Abre su pantalla sin preparar páginas. También puedes elegir páginas concretas.
- Diagnóstico: dice qué falla (red, firewall, OBS, ATEM, botones) y cómo arreglarlo.
- Asistente de bienvenida: conecta el teléfono, OBS y el ATEM paso a paso y añade las páginas que necesites.
- Pon tu marca: nombre, logo y color en el panel, la pantalla de reposo y, si quieres, el icono del teléfono.
- Marcador de un partido en OBS, con tantos, reloj y partes, que se lleva desde uno o varios teléfonos.
- Informe al terminar cada directo o grabación: duración, incidencias, escenas y momentos, para imprimir o guardar en PDF.
- Pone en el ATEM la cámara que elijas para cada escena de OBS.
- Convierte un teléfono en la luz de una cámara (tally): muestra lo que sale de OBS, con el borde rojo al aire y verde en previo.
- Intercom para todo el equipo: cada persona habla y oye a los demás desde su teléfono. Los camarógrafos ven además la imagen final de OBS, su luz de cámara, los avisos y la cuenta atrás. Se puede hablar solo a un grupo o solo con dirección, llamar a quien no contesta, cerrar micros olvidados y repetir la última frase. La voz va comprimida y la imagen se adapta al número de teléfonos, para no saturar la Wi-Fi.
- Lleva la escaleta del programa: un toque pasa de bloque y cambia a la vez la cámara, la escena y los rótulos. El presentador y los camarógrafos ven qué toca, qué sigue y cuánto queda.
- Ensaya la escaleta con sus tiempos, sin tocar el ATEM ni OBS.
- Pone en OBS rótulos animados con el nombre y el cargo de cada persona, desde una lista, y una cuenta atrás de inicio para el público.
- Pone en pantalla el comentario del chat de Twitch que elijas, y tu logo, con cuatro diseños y tu color.
- Prepara los capítulos de YouTube a partir de la escaleta y de los momentos marcados.
- Lleva páginas de botones a otro PC en un archivo, sin tocar las que ya tenga.
- Repite a cámara lenta los últimos segundos, con el búfer de repetición de OBS, y vuelve sola a la escena anterior.
- Hace votaciones y sorteos con el chat de Twitch, y muestra el resultado en OBS.
- Recibe preguntas del público con un código QR, para los teléfonos de la misma Wi-Fi. No se publica ninguna sin que la elijas.
- Pasa un texto en movimiento por abajo y rota los logos de tus patrocinadores, con el tiempo que ha salido cada uno.
- Ajusta desde el teléfono las cámaras Blackmagic conectadas al ATEM: enfoque, iris, ganancia, color y obturador. También el croma y las fotos del ATEM.
- Mueve cámaras PTZ que usen VISCA por red y guarda sus posiciones.
- El equipo se envía mensajes escritos, comparte una lista de comprobación y sigue un plan de planos. Cada camarógrafo ve cuál le toca y cuál viene después.
- Da un código QR por función: quien lo escanea ya llega como camarógrafo, sonido, dirección o presentador.
- Graba el intercom para repasarlo. Mientras graba, todos los puestos lo avisan.
- Corrige el retardo entre la voz y la imagen, y baja sola la música de OBS cuando alguien habla.
- Guarda varios perfiles, con sus páginas y su marca, y cambia de uno a otro con un botón.
- Busca archivos y programas del PC y los abre desde el teléfono.
- El panel del teléfono y el editor están también en inglés.
- Cada persona prueba su voz antes de empezar, y quien dirige ve quién la tiene lista.
- Cambia sola entre varias cámaras o escenas, y se para en cuanto alguien elige otra a mano.
- Tiene una pantalla para quien presenta, con la hora, el tiempo en directo, los temporizadores y los mensajes que le envía el equipo.
- Tiene botones deslizantes para el volumen del PC, de un programa o de una fuente de OBS, y para el brillo.
- Reúne tus botones más usados en una página de favoritos.
- Deja elegir el tamaño de los botones en cada teléfono.
- Guarda una copia de tus botones cada día que los cambias y conserva las 14 últimas.
- Apunta los fallos en un registro y prepara un informe, sin PIN ni contraseñas, para pedir ayuda.
- Pasa textos y enlaces entre el teléfono y el PC, y envía fotos del teléfono a una carpeta del PC, sin salir de tu red.
- Muestra las ventanas abiertas en el PC y permite cambiar entre ellas, minimizarlas o cerrarlas.
- Suspende, reinicia o apaga el PC, con una cuenta atrás que se puede cancelar.
- Controla OBS con botones o con un panel que muestra la imagen en vivo, las escenas, sus elementos, el sonido, el modo estudio, las transiciones, la repetición y la cámara virtual.
- Muestra en vivo el nivel de sonido de cada fuente de OBS y avisa si satura o si hablas con el micrófono silenciado.
- Avisa en el teléfono si, al emitir o grabar, el micrófono está silenciado, queda poco espacio, se pierden fotogramas o se corta la conexión.
- Tiene una pantalla de ajustes en el teléfono: tema, reposo, brillo, instalación y versión. Desde ahí se puede abrir en el PC el instalador de una versión nueva, que se confirma en el PC.
- El botón Atrás del teléfono cierra lo que esté abierto o vuelve a la página de botones anterior.
- Se puede añadir a la pantalla de inicio del teléfono con su propio icono.
- Muestra la hora y el uso de CPU y RAM.
- Incluye un editor visual para cambiar los botones desde el PC, con copia de seguridad.
- Trae plantillas para OBS, FL Studio, Blender, Photoshop, Premiere Pro, DaVinci Resolve y otros programas.
- Tiene seis temas de color.
- Muestra el icono real de cada programa y admite imágenes propias.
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
4. En el PC, pulsa **Autorizar** si los dos muestran el mismo número.

<img src="docs/ventana.png" alt="Ventana de MiDeck con el código QR, la dirección y el PIN" width="525">

Para actualizar, abre el instalador nuevo: conserva tus botones y tu PIN. Para quitarlo, usa **Configuración → Aplicaciones** de Windows.

Si prefieres no instalar nada, descarga `MiDeck.zip`, extráelo en una carpeta fija y abre `MiDeck.exe`.

Puedes cerrar la ventana: MiDeck sigue funcionando. Para salir, haz clic derecho en su icono junto al reloj.

El programa no tiene firma digital, así que Windows puede avisar de que no lo reconoce. Si lo prefieres, compílalo tú mismo.

El [manual en PDF](docs/manual.pdf) lo explica paso a paso, con solución de problemas.

### Compilar desde el código

Descarga o clona el repositorio y ejecuta `Compilar.cmd`. Crea `MiDeck.exe` y un `config.json` con los botones de ejemplo. `CrearInstalador.cmd` crea además `Instalar-MiDeck.exe`.

`Probar.cmd` pasa las pruebas automáticas, en un minuto, más o menos. Usa una copia aparte, con un OBS y un ATEM simulados: no pulsa teclas, no cambia el sonido y no toca el MiDeck que tengas instalado.

## Cambiar los botones

Pulsa **Cambiar los botones** en la ventana de MiDeck o abre `http://127.0.0.1:8765/editor` en el PC.

Para controlar OBS o un mezclador ATEM, pulsa **Conectar OBS** o **Conectar ATEM** en esa misma ventana y sigue los pasos. El control del ATEM, de sus cámaras y de las cámaras PTZ se ha probado con equipos simulados, todavía no con unos reales: haz una prueba antes de un directo.

![Editor de MiDeck](docs/editor.png)

## Seguridad

MiDeck puede pulsar teclas y abrir programas en tu PC, así que conviene saber cómo se protege:

- El código QR incluye el PIN: no lo compartas ni lo muestres en un stream.
- El panel pide un PIN de 6 cifras y se bloquea un minuto tras 5 intentos fallidos.
- Cada teléfono nuevo se autoriza una vez en el PC, comparando un número. Desde **Teléfonos** puedes quitarle el acceso o limitarlo a algunas páginas: el PC rechaza todo lo demás.
- Solo atiende direcciones de red privada.
- El teléfono solo puede pulsar botones ya configurados, salvo que añadas el ratón táctil o la pantalla del PC: con ellos puede manejar el PC entero. El botón de ventanas abiertas enseña sus títulos y permite cerrarlas. El de pasar textos y fotos permite leer el texto copiado en el PC, salvo lo que un gestor de contraseñas marque como privado; guardar fotos necesita además tu permiso en el PC. El de control del PC permite forzar el cierre de programas. El editor únicamente responde desde el propio PC.
- La grabación de macros solo se inicia desde el editor, muestra un aviso mientras dura, se detiene al minuto y no guarda nada hasta que pulsas **Guardar**. No escribas contraseñas mientras grabas.
- La página de preguntas del público no pide PIN, pero solo sirve para enviar una pregunta y deja de funcionar al cerrarlas. El botón de buscar archivos muestra los nombres de lo que hay en tus carpetas y permite abrirlo en el PC.
- El clima se consulta en [Open-Meteo](https://open-meteo.com/) con la posición aproximada de la ciudad que elijas, y solo si creas un botón de clima.
- El chat se lee de Twitch con una conexión cifrada y anónima, y solo si usas un botón de chat, de votación o de sorteo.
- La conexión normal es HTTP sin cifrar. Para usar el micrófono del teléfono hay otra cifrada, con un certificado que crea cada PC. Usa MiDeck en tu red de casa, no en redes públicas.

`pin.txt`, `config.json`, `config.respaldo.json`, `telefonos.json`, `seguro.pfx`, `notas.json`, `contadores.json`, `obs.json`, `atem.json`, `usos.json`, `herramientas.json`, `registro.txt`, `registro.anterior.txt` y las carpetas `imagenes`, `sonidos`, `contadores`, `copias` y `perfiles` pueden contener datos privados y están excluidos de Git.

## Archivos

| Archivo | Contenido |
| --- | --- |
| `MiDeck.cs` | Programa del PC: ventana, servidor, teclado, audio y conexión con OBS |
| `Instalador.cs` | Instalador y desinstalador |
| `MiDeck.ico` | Icono del programa |
| `index.html` | Panel del teléfono, compatible con navegadores antiguos |
| `editor.html` | Editor visual |
| `iconos.js` | Iconos que comparten el panel y el editor |
| `ingles.txt` | Textos en inglés |
| `config.ejemplo.json` | Botones de ejemplo |
| `Probar.cmd` y `pruebas` | Pruebas automáticas |

NDI® es una marca registrada de Vizrt NDI AB. ATEM es un producto de Blackmagic Design; este proyecto no tiene relación con esa empresa.

## Licencia

[MIT](LICENSE)
