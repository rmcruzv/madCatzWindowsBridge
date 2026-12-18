# Preguntas frecuentes

*[Read in English](FAQ.md)*

### ¿Por qué el volante necesita todo esto? En la Xbox funciona.

Windows lo reconoce como accesorio de Xbox, pero Microsoft nunca expuso los volantes de Xbox One a los juegos de PC: DirectInput, XInput, Windows.Gaming.Input y GameInput lo ignoran. MadCatzBridge habla directamente con él y crea un volante virtual (vJoy) que los juegos sí entienden.

### ¿Es seguro? ¿Qué cambia en mi PC?

| Qué cambia | Cómo deshacerlo |
|---|---|
| Instala **vJoy**, un joystick virtual de código abierto muy conocido | Configuración → Aplicaciones → vJoy |
| Instala **.NET 8 Desktop Runtime** (Microsoft) si falta | Configuración → Aplicaciones |
| Cambia el driver del volante a **WinUSB** con Zadig | El desinstalador ofrece volver al driver original |
| Copia MadCatzBridge a `C:\Program Files\MadCatzBridge` y agrega un acceso en el menú Inicio (y el inicio con Windows, si quieres) | El desinstalador los quita |

La app no está firmada, así que SmartScreen puede advertir. Todo el código está aquí si quieres revisarlo o compilarlo tú.

### ¿El volante sigue funcionando en mi Xbox?

Sí. El cambio de driver solo afecta a este PC; el volante no se modifica. La calibración de pedales se guarda en el volante, pero es una función propia del volante y funciona igual en la consola.

### ¿Con qué juegos funciona?

Con cualquier juego que admita volantes DirectInput con force feedback. Probados: **Assetto Corsa**, **Assetto Corsa Competizione**, **Assetto Corsa EVO** (desde la 1.0.4), **Automobilista 2** y **Le Mans Ultimate**. Otros (rFactor 2, iRacing, BeamNG, KartKraft, Euro Truck Simulator 2, F1/DiRT…) deberían funcionar igual; se agradecen los reportes.

### El juego no muestra "Mad Catz Racing Wheel".

Busca **vJoy Device**. Algunos juegos leen el nombre del driver y no del registro. Además, reinicia el juego después de que MadCatzBridge haya corrido una vez.

### El force feedback lleva el volante hacia un lado en vez de centrarlo.

La dirección de la fuerza está invertida. Cambia *Invertir fuerza* en MadCatzBridge **o** la opción de invertir FFB del juego, pero no las dos. Con los botones *Empujar a la izquierda / derecha* de la ventana puedes comprobar que el volante gira hacia donde dice.

### En Le Mans Ultimate la fuerza va al revés.

Activa la opción de invertir el force feedback dentro del juego y después reinicia el FFB desde el juego.

### Los menús del juego se mueven solos.

El acelerador va en el eje Y, y suelto queda en un extremo, que algunos juegos (Automobilista 2) leen como una dirección pulsada. Activa *Pedales compatibles con menús* en la configuración de MadCatzBridge y reasigna el acelerador (eje Rz). Si la casilla está desactivada, ejecuta de nuevo el instalador para añadir el eje Rz a vJoy.

### Automobilista 2: zona muerta al empezar a girar.

Al principio del giro el coche casi no responde y después reacciona más rápido. MadCatzBridge envía la dirección a vJoy sin curva ni zona muerta, así que conviene revisar los ajustes del juego. Lo que mejor ha funcionado:
- amortiguación de MadCatzBridge en 0;
- *Steering Deadzone* y *Speed Sensitivity* en 0;
- *Controller Damping* en 0 (suaviza la entrada y la retrasa);
- *Steering Sensitivity* en 90;
- repetir *Calibrate Wheel*; si el volante del juego gira menos que el tuyo, en el paso de 90° sostén un poco menos (75–80°).

El volante del juego se detiene en el tope de dirección de cada coche, aunque el tuyo siga girando. Eso es normal.

### La fuerza es muy débil / muy fuerte / vibra demasiado.

- **Intensidad:** *Fuerza* en la ventana de configuración (hasta 150 %), más la ganancia de FFB del propio juego.
- **Sensación:** la *Amortiguación* agrega resistencia y calma las oscilaciones; bájala si el volante se siente pesado.
- **Saturación:** si la fuerza se siente plana en cargas altas, baja la ganancia del juego.

### Los pedales llegan al 100 % a mitad de recorrido.

Recalibra el volante. Los pasos están en el README y en la app (*Cómo calibrar los pedales*).

### LSB / RSB no funcionan.

Es normal con los pedales conectados: el volante no envía nada por esas dos levas, así que ningún programa en el PC puede leerlas. Sin pedales sí funcionan, como botones 5 / 6, y las levas LB / RB pasan a ser freno y acelerador. La tabla completa está en el [README](../README.es.md).

### El botón Xbox funciona solo a ratos / el volante se desconecta solo.

Suele ser un problema de cableado dentro del volante: el cable que pasa por la columna se dobla al girar. Señales: la luz del botón Xbox parpadea un instante (el volante se reinicia), el registro muestra "Esperando el volante..." seguido de "Volante conectado." y los pedales mandan valores aleatorios. Revisa la fuente de corriente, usa un puerto USB trasero sin hubs y gira el volante despacio de tope a tope para encontrar el ángulo donde falla.

### El auto baja dos marchas / cambia solo.

Medimos las levas: cada pulsación llega exactamente una vez, sin rebotes. Revisa el juego:
- ayudas de cambio, como cambio automático o protección de reducción;
- asignaciones duplicadas, por ejemplo "bajar marcha" también en la cruceta;
- varios perfiles de control.

Para registrar tus pulsaciones de levas en milisegundos, ejecuta `MadCatzBridge.exe --paddles --seconds 900` y juega.

### Dice "vJoy está en uso por otro programa".

Otro programa está alimentando el dispositivo vJoy 1: otro MadCatzBridge, vJoyFeeder, FreePIE, UCR… Ciérralo, o usa otro dispositivo vJoy: configúralo en vJoyConf (ejes X/Y/Z, 13 botones o más, FFB) y pon `"Device": N` en `settings.json`.

### Después de una actualización de Windows / en otro puerto USB no detecta el volante.

Vuelve a ejecutar `install.cmd`; solo rehace lo que falte.

### ¿Sirve para otro volante de Xbox?

Quizá, con cambios en el código. Mira [PORTING.md](PORTING.md) (en inglés).

### ¿Dónde están la configuración y el registro?

- Configuración: `%APPDATA%\MadCatzBridge\settings.json`
- Registro: `%LOCALAPPDATA%\MadCatzBridge\bridge.log`, también desde la app con *Abrir registro*.

Para un registro detallado, usa *MadCatzBridge (diagnóstico)* del menú Inicio. Adjunta el registro cuando reportes un problema.
