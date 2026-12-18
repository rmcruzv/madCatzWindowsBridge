# MadCatzBridge

*[Read in English](README.md)*

Usa el **volante Mad Catz Force Feedback Racing Wheel para Xbox One** (USB `0738:4503`) en PC con Windows 10/11, **con force feedback**, en juegos como **Assetto Corsa Competizione** y **Le Mans Ultimate**.

Windows reconoce este volante como un accesorio de Xbox, pero ningún juego de PC lo ve: ni DirectInput, ni XInput, ni Windows.Gaming.Input, ni GameInput. MadCatzBridge habla directamente con el volante con el protocolo de Xbox (GIP) y lo presenta como un joystick DirectInput normal mediante [vJoy](https://github.com/jshafer817/vJoy). La fuerza que piden los juegos se convierte en las "ecuaciones" de fuerza que el volante ejecuta por sí mismo.

## Instalación

1. Descarga el ZIP de la última versión (*Releases*) y **descomprímelo completo**.
2. Conecta el volante por USB.
3. Doble clic en **`install.cmd`** y acepta los permisos de administrador. El instalador:
   - instala .NET 8 Desktop Runtime si falta;
   - instala vJoy 2.1.9.1 si no lo tienes; Windows puede pedirte que confíes en el driver de "Shaul Eizikovich";
   - configura el dispositivo vJoy 1 con ejes X/Y/Z/Rz, 16 botones y force feedback;
   - abre [Zadig](https://zadig.akeo.ie/) para cambiar el driver del volante a **WinUSB**. Sigue las instrucciones que aparecen en pantalla y elige tu volante en la lista (aparece con el nombre que muestra el instalador, p. ej. *Mad Catz Xbox One Force Feedback Wheel*; el USB ID bajo la lista debe ser `0738 4503`);
   - instala MadCatzBridge en `C:\Program Files\MadCatzBridge` y, si quieres, lo inicia con Windows.

Este paso se hace **una vez por PC**. Si conectas el volante en otro puerto USB, normalmente sigue funcionando; si no, vuelve a ejecutar el instalador.

> Windows SmartScreen puede advertir que la aplicación no está firmada: *Más información → Ejecutar de todas formas*.

La app y el instalador usan español si Windows está en español, e inglés en otro caso. El idioma de la app se puede cambiar en su ventana de configuración.

## Uso

MadCatzBridge vive en la bandeja del sistema, junto al reloj. El color del icono indica el estado:

| Color | Estado |
|---|---|
| 🟢 verde | volante conectado y funcionando |
| ⚪ gris | esperando el volante (se reconecta solo al enchufarlo) |
| 🔴 rojo | falta algo: pasa el ratón por encima o abre la ventana para ver qué |

Con **clic** en el icono se abre la ventana de configuración:
- vista en vivo del volante, los pedales y los botones;
- curvas y zona muerta de los pedales;
- **fuerza**, **amortiguación**, **invertir fuerza** y botones de prueba que empujan el volante a cada lado;
- idioma, iniciar con Windows, registro, `joy.cpl`.

Con **clic derecho** aparece un menú rápido con las opciones principales.

### Configuración en el juego

Elige el dispositivo **Mad Catz Racing Wheel**. MadCatzBridge le pone ese nombre al dispositivo vJoy para que lo muestren los juegos DirectInput (ACC, LMU, `joy.cpl`); vuelve a abrir el juego después del primer arranque. Los programas que leen el nombre directamente del driver (SDL, Steam Input) siguen mostrando **vJoy Device**. El cambio de nombre se puede desactivar en la ventana de configuración; al cambiarlo puede que tengas que reasignar los controles.

| Control | vJoy |
|---|---|
| Volante | eje X |
| Acelerador | eje Y (o Rz, ver abajo) |
| Freno | eje Z |
| A, B, X, Y | botones 1–4 |
| Leva izquierda / derecha | botones 5 / 6 |
| View / Menu | botones 7 / 8 |
| Botón Xbox | botón 9 |
| Cruceta ↑ ↓ ← → | botones 10–13 |

**Las levas cambian según si los pedales están conectados.** Lo decide el propio volante:

| Leva | Sin pedales | Con pedales |
|---|---|---|
| LB (arriba izquierda) | freno | botón 5 |
| RB (arriba derecha) | acelerador | botón 6 |
| LSB (abajo izquierda) | botón 5 | no envía nada |
| RSB (abajo derecha) | botón 6 | no envía nada |

El volante tiene un interruptor físico de 720° / 900°. En **ACC**, ajusta *Steer Lock* igual que el interruptor (900 o 720). Si la fuerza tira hacia el lado contrario (el volante "se escapa" en vez de volver al centro), cambia *Invertir fuerza* en MadCatzBridge **o** la opción de invertir FFB del juego, pero no las dos.

**Le Mans Ultimate:** activa la opción de invertir el force feedback en el juego y después reinicia el FFB desde el juego.

**Menús que se mueven solos (Automobilista 2):** con el pedal suelto, el eje Y está en un extremo y algunos juegos lo leen como "arriba" en sus menús. Activa *Pedales compatibles con menús* en la ventana de configuración: el acelerador pasa al eje **Rz** (reasígnalo en el juego).

**Automobilista 2** (probado):

- Activa *Pedales compatibles con menús* en MadCatzBridge antes de asignar nada.
- AMS2 no tiene perfil para este volante: en *Control Scheme* usa **Legacy / Legacy Wheels**, con pedales *Separate*.
- Asigna la dirección al eje X, el acelerador a Rz y el freno a Z, y usa *Calibrate Wheel*.
- En *Configuration*: *Steering Sensitivity* 90, y *Steering Deadzone*, *Speed Sensitivity* y *Controller Damping* en 0.
- En MadCatzBridge, pon **Amortiguación** en 0.
- Puede quedar una zona muerta al empezar a girar, tras la cual el giro responde más rápido. Ver las [preguntas frecuentes](docs/FAQ.es.md#automobilista-2-zona-muerta-al-empezar-a-girar).

### Juegos probados

| Juego | Notas |
|---|---|
| Assetto Corsa | funciona |
| Assetto Corsa Competizione | funciona |
| Assetto Corsa EVO | funciona desde la versión 1.0.4 |
| Automobilista 2 | requiere los ajustes de arriba |
| Le Mans Ultimate | invertir FFB en el juego y reiniciar el FFB |

### Pedales

Si el acelerador o el freno llegan al 100 % mucho antes del fondo, **recalibra el volante**. El volante guarda el rango de los pedales en su memoria, y si ese rango queda mal, se satura a mitad de recorrido. Para recalibrarlo:

1. Cierra MadCatzBridge (clic derecho en el icono → **Salir**) y desconecta el USB del volante, dejándolo conectado a la corriente.
2. Mantén presionados **cruceta izquierda + cruceta derecha + X** y, sin soltarlos, vuelve a conectar el USB. La luz sobre el botón Xbox parpadea.
3. Aprieta y suelta **todas las levas**, y pisa **a fondo y suelta** el acelerador y el freno, un par de veces cada uno.
4. Presiona **View + Menu** para salir del modo calibración.
5. Abre MadCatzBridge y comprueba en la ventana que las barras recorren todo el pedal.

Estas instrucciones también están en la ventana de configuración, en el botón *Cómo calibrar los pedales*.

En la misma ventana puedes elegir una **curva** para cada pedal (de *Lineal* a *Máxima*); una curva más suave da más control fino al principio del recorrido. La **zona muerta** ignora el ruido del sensor con el pedal suelto.

Las barras muestran dos lecturas:
- azul: lo que recibe el juego;
- naranja: la lectura real del pedal.

## Solución de problemas

- **Icono rojo "sin el driver WinUSB"**: vuelve a ejecutar `install.cmd`.
- **"vJoy está en uso por otro programa"**: cierra otros feeders de vJoy (por ejemplo, otro MadCatzBridge o vJoyFeeder).
- **No hay fuerza**: abre *MadCatzBridge (diagnóstico)* desde el menú Inicio, entra a pista y revisa que aparezcan líneas `Constant #1: magnitude=...`.
- **Comprobar los ejes**: Win+R → `joy.cpl` → Mad Catz Racing Wheel → Propiedades.

Más respuestas en las **[preguntas frecuentes](docs/FAQ.es.md)**.

## Desinstalar

Ve a *Configuración → Aplicaciones → MadCatzBridge*, o ejecuta `uninstall.cmd`. El desinstalador te ofrece devolver el volante al driver original de Windows. vJoy no se desinstala automáticamente.

## Limitaciones

- Solo se probó con el modelo de Xbox One `0738:4503`.
- Efectos soportados:
  - constante, rampa y periódicos (seno, cuadrada, triangular y sierra);
  - resorte y amortiguación, que se calculan en el propio volante.
  - fricción e inercia, envolventes, y centro, zona muerta y saturación del resorte (calculados en el PC).
- Los efectos personalizados (custom) se ignoran.
- Con los pedales conectados, las levas LSB y RSB no envían nada (comportamiento del volante).
- Mientras el driver WinUSB está instalado, el volante no funciona con el driver de Xbox de Windows. Para volver al driver original, usa el desinstalador.

## Compilar desde el código

Requisitos: Windows, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build MadCatzBridge.sln -c Release   # app + herramientas de investigación
.\build-release.ps1                          # dist\MadCatzBridge-vX.Y.Z.zip (+ -source.zip)
```

| Carpeta | Contenido |
|---|---|
| [`src/MadCatzBridge/`](src/MadCatzBridge) | la app de la bandeja: puente vJoy, motor FFB, ventana de configuración |
| [`src/Gip/`](src/Gip) | protocolo GIP sobre WinUSB y los IDs USB del volante (`WheelIds.cs`) |
| [`installer/`](installer) | scripts de instalación y desinstalación |
| [`tools/`](tools) | herramientas de investigación usadas para descifrar el volante |
| [`docs/`](docs) | [notas del protocolo](docs/PROTOCOL.md), [adaptar a otros volantes](docs/PORTING.md), [preguntas frecuentes](docs/FAQ.es.md) |

Para preparar el entorno de desarrollo (editor, vJoy, WinUSB, perfiles de depuración, publicación), sigue **[docs/DEVELOPMENT.es.md](docs/DEVELOPMENT.es.md)**. El resto de la documentación técnica está en inglés. Para colaborar, mira [CONTRIBUTING.md](CONTRIBUTING.md); los issues pueden ser en español.

### Opciones de línea de comandos

| Opción | Efecto |
|---|---|
| `--console` | muestra una consola con el estado en vivo |
| `--verbose` | registra los efectos FFB que llegan |
| `--raw` | registra los bytes crudos de entrada (para descubrir botones) |
| `--paddles` | registra cada pulsación de las levas en ms (para detectar rebotes) |
| `--seconds N` | sale después de N segundos |
| `--check` | comprueba vJoy y el volante, y sale |
| `--lang es\|en` | fuerza el idioma |
| `--gain N`, `--damper N` | cambia fuerza / amortiguación (1 = 100 %) |
| `--no-invert` | no invierte la fuerza |
| `--autostart on\|off` | activa/desactiva el inicio con Windows |

### Cómo funciona

- El volante habla GIP, el protocolo de los accesorios de Xbox One, documentado por Microsoft en [aka.ms/gipdocs](https://aka.ms/gipdocs):
  - *H001861* describe los volantes;
  - *H001443* describe el lenguaje de ecuaciones.
- Al conectarse, MadCatzBridge:
  1. enciende el volante (`0x05`);
  2. carga una ecuación de fuerza (`0x0D`) y la inicia (`0x0C`).
- La ecuación calcula en el volante:
  `fuerza = mem[0] + posición × mem[1] + velocidad × mem[2]`
- MadCatzBridge mezcla a ~500 Hz los efectos DirectInput que recibe vJoy y actualiza `mem[0..2]` con el mensaje `0x0B`.

Todos los detalles están en [docs/PROTOCOL.md](docs/PROTOCOL.md). ¿Tienes otro volante de Xbox que los juegos de PC no ven? Lee [docs/PORTING.md](docs/PORTING.md).

## Créditos y aviso

- [vJoy](https://github.com/jshafer817/vJoy): joystick virtual.
- [Zadig / libwdi](https://github.com/pbatard/libwdi): instalación de WinUSB.
- Documentación GIP de Microsoft.

Proyecto independiente, sin relación con Mad Catz ni con Microsoft. Úsalo bajo tu propio riesgo. Licencia [MIT](LICENSE).
