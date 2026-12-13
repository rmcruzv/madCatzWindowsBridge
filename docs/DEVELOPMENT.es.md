# Entorno de desarrollo

*[Read in English](DEVELOPMENT.md)*

Cómo preparar un PC para compilar, ejecutar, depurar y publicar MadCatzBridge.

## 1. Requisitos

| Qué | Para qué | Cómo obtenerlo |
|---|---|---|
| Windows 10/11 x64 | WinUSB, vJoy y WinForms solo existen en Windows | — |
| **.NET 8 SDK** | compila todo | `winget install Microsoft.DotNet.SDK.8` |
| **Git** | control de versiones | `winget install --id Git.Git -e` |
| Un editor | | **Visual Studio 2022** (carga de trabajo "Desarrollo de escritorio de .NET"), **VS Code** + *C# Dev Kit*, o **JetBrains Rider** |
| **vJoy 2.1.9.1** con el dispositivo 1 configurado | la app lo alimenta | lo instala `installer/install.cmd` |
| **Driver WinUSB** en el volante | la app habla con el volante a través de él | lo instala `installer/install.cmd` (Zadig) |
| El volante | para probar de verdad | — |

Lo más fácil para tener vJoy y el driver es instalar la versión publicada una vez: ejecuta `installer\install.cmd` desde el repositorio o desde un ZIP de release. Como vas a ejecutar la app desde el código, puedes responder **No** a "iniciar con Windows".

Si vas a tocar el protocolo, conviene descargar la [documentación GIP de Microsoft](https://aka.ms/gipdocs) (H001861 volantes, H001443 ecuaciones).

## 2. Obtener el código y compilar

```powershell
git clone https://github.com/rmcruzv/madCatzWindowsBridge.git
cd madCatzWindowsBridge
dotnet build MadCatzBridge.sln -c Debug
```

`MadCatzBridge.sln` contiene la app (`src/MadCatzBridge`) y las herramientas de investigación (`tools/*`). No hay dependencias externas, salvo un paquete NuGet que usa `tools/FfbTest` (SharpDX.DirectInput) y que se restaura solo.

## 3. Ejecutar y depurar

**Solo un programa a la vez puede usar el volante y el dispositivo vJoy 1.** Cierra el MadCatzBridge instalado (icono → Salir) antes de ejecutarlo desde el código. Si no, verás "vJoy está en uso por otro programa" o el volante no se abrirá.

### Desde la línea de comandos

```powershell
dotnet run --project src/MadCatzBridge                          # app de bandeja
dotnet run --project src/MadCatzBridge -- --console --verbose   # consola + registro FFB
dotnet run --project src/MadCatzBridge -- --raw --seconds 60    # bytes crudos de entrada
```

Todas las opciones están en el [README](../README.es.md#opciones-de-línea-de-comandos).

### Desde un IDE

`src/MadCatzBridge/Properties/launchSettings.json` define perfiles de depuración listos: *Tray app*, *Console (verbose FFB)*, *Console (raw input bytes)*, *Console (paddle timing)*, *Check setup*, y la app en inglés o español. Elige uno en el menú de ejecución de Visual Studio o Rider, o en C# Dev Kit de VS Code, y pulsa F5.

Consejos para depurar:
- **Puntos de interrupción y FFB:** un punto de interrupción en el camino del FFB detiene el ciclo de ~500 Hz. El volante mantiene la última fuerza recibida, así que **suelta el volante** antes de pausar.
- **Primer arranque:** la configuración está en `%APPDATA%\MadCatzBridge\settings.json`. Bórrala para ver el comportamiento del primer arranque (se abre la ventana de configuración).
- **Registro:** `%LOCALAPPDATA%\MadCatzBridge\bridge.log`. El modo consola muestra las mismas líneas.

### Probar el force feedback sin un juego

Con la app corriendo (en cualquier modo), ejecuta:

```powershell
dotnet run --project tools/FfbTest
```

Se comporta como un juego DirectInput: +30 % durante 1 s (el volante gira a la derecha) y luego −30 %. Los botones *Empujar a la izquierda / derecha* de la ventana prueban solo el camino GIP, sin vJoy.

## 4. Dónde está cada cosa

| Área | Archivo |
|---|---|
| IDs USB del volante | `src/Gip/WheelIds.cs` |
| Acceso WinUSB | `src/Gip/WinUsbDevice.cs` |
| Tramas GIP, ACKs, lectura de entradas, mensajes FFB | `src/Gip/GipSession.cs` |
| Ciclo principal: comprobación de vJoy, reconexión, mapeo de ejes y botones | `src/MadCatzBridge/Bridge.cs` (`ButtonMap`, `Run`) |
| Efectos FFB de vJoy → memoria de la ecuación del volante | `src/MadCatzBridge/FfbEngine.cs` |
| Icono y menú de la bandeja | `src/MadCatzBridge/TrayApp.cs` |
| Ventana de configuración | `src/MadCatzBridge/SettingsForm.cs` |
| Configuración guardada | `src/MadCatzBridge/Settings.cs` |
| Traducciones | `src/MadCatzBridge/Loc.cs` + `L.T("es", "en")` en línea |
| Nombre que muestran los juegos | `src/MadCatzBridge/DeviceName.cs` |
| P/Invoke de vJoy | `src/MadCatzBridge/VJoy.cs` (carga `vJoyInterface.dll` desde la carpeta de vJoy) |
| Instalador | `installer/install.ps1`, `uninstall.ps1` (bilingües con `T 'es' 'en'`) |

El protocolo está explicado en [PROTOCOL.md](PROTOCOL.md). Para otros volantes, mira [PORTING.md](PORTING.md).

## 5. Convenciones

- **Textos para el usuario:** siempre en los dos idiomas, `L.T("Texto en español", "English text")`. El idioma sale de Windows, o de `Settings.Language` / `--lang`.
- **Comentarios y registros técnicos:** en inglés.
- **Configuración:** las opciones nuevas van en `Settings.cs` con un valor por defecto seguro. Los `settings.json` antiguos siguen funcionando porque lo que falta toma el valor por defecto.
- **Dependencias:** la app no tiene ninguna y conviene mantenerlo así. El release es un exe de ~230 KB que depende del runtime de .NET.

## 6. Publicar una versión

1. Sube `<Version>` en `src/MadCatzBridge/MadCatzBridge.csproj` y agrega una entrada en `CHANGELOG.md`.
2. Ejecuta `.\build-release.ps1`. Genera:
   - `dist\MadCatzBridge-vX.Y.Z.zip`: lo que descargan los usuarios (exe, instalador, README, FAQ, licencia);
   - `dist\MadCatzBridge-vX.Y.Z-source.zip`: una copia del código;
   - `dist\instalador\`: el ZIP descomprimido, para probar el instalador en tu PC.
3. Prueba con `dist\instalador\install.cmd`: instala, usa el volante en un juego, desinstala.
4. Haz commit, crea la etiqueta (`git tag vX.Y.Z`), sube los cambios y crea un *Release* en GitHub con el ZIP adjunto.

`dist/` está ignorada por git, así que nunca subas compilados.

## 7. Antes de subir cambios

- No subas capturas, registros ni imágenes que muestren el **número de serie** del volante o tu carpeta de usuario. `captures/` y `*.log` ya están en `.gitignore`.
- No subas `GameInputRedist.dll`: es de Microsoft, mira [tools/README.md](../tools/README.md).
- Ejecuta `dotnet build MadCatzBridge.sln -c Release` y comprueba que compila con 0 errores.
