# MadCatzBridge

*[Leer en español](README.es.md)*

Use the **Mad Catz Force Feedback Racing Wheel for Xbox One** (USB `0738:4503`) on a Windows 10/11 PC, **with force feedback**, in games such as **Assetto Corsa Competizione** and **Le Mans Ultimate**.

Windows recognizes this wheel as an Xbox accessory, but no PC game can see it: not DirectInput, XInput, Windows.Gaming.Input or GameInput. MadCatzBridge talks to the wheel directly using the Xbox protocol (GIP) and presents it as a regular DirectInput joystick through [vJoy](https://github.com/jshafer817/vJoy). The forces games request are translated into the force "equations" the wheel runs on its own.

## Installation

1. Download the ZIP of the latest version (*Releases*) and **extract all of it**.
2. Plug the wheel in via USB.
3. Double-click **`install.cmd`** and accept the administrator prompt. The installer:
   - installs the .NET 8 Desktop Runtime if missing;
   - installs vJoy 2.1.9.1 if you don't have it; Windows may ask you to trust the driver from "Shaul Eizikovich";
   - configures vJoy device 1 with X/Y/Z/Rz axes, 16 buttons and force feedback;
   - opens [Zadig](https://zadig.akeo.ie/) to switch the wheel's driver to **WinUSB**. Follow the on-screen steps and pick your wheel in the list (it appears under the name the installer shows, e.g. *Mad Catz Xbox One Force Feedback Wheel*; the USB ID shown below the list should be `0738 4503`);
   - installs MadCatzBridge in `C:\Program Files\MadCatzBridge` and, if you want, starts it with Windows.

You do this **once per PC**. If you plug the wheel into a different USB port it usually keeps working; if not, run the installer again.

> Windows SmartScreen may warn that the app is not signed: *More info → Run anyway*.

The app and the installer use Spanish when Windows is in Spanish and English otherwise. You can change the app's language in its settings window.

## Usage

MadCatzBridge lives in the system tray, next to the clock. The icon color shows the status:

| Color | Status |
|---|---|
| 🟢 green | wheel connected and working |
| ⚪ gray | waiting for the wheel (reconnects automatically when plugged in) |
| 🔴 red | something is missing: hover the icon or open the window to see what |

**Click** the icon to open the settings window:
- live view of the steering, pedals and buttons;
- pedal curves and dead zone;
- **force**, **damper**, **invert force** and test buttons that push the wheel left/right;
- language, start with Windows, log, `joy.cpl`.

**Right-click** gives a quick menu with the same main options.

### In-game setup

Choose the **Mad Catz Racing Wheel** device. MadCatzBridge gives the vJoy device that name so DirectInput games (ACC, LMU, `joy.cpl`) show it; reopen the game after the first start. Programs that read the driver's name directly (SDL, Steam Input) still show **vJoy Device**. You can turn the rename off in the settings window; you may need to rebind your controls after changing it.

| Control | vJoy |
|---|---|
| Steering | X axis |
| Throttle | Y axis (or Rz, see below) |
| Brake | Z axis |
| A, B, X, Y | buttons 1–4 |
| Left / right paddle | buttons 5 / 6 |
| View / Menu | buttons 7 / 8 |
| Xbox button | button 9 |
| D-pad ↑ ↓ ← → | buttons 10–13 |

**The paddles change with the pedals plugged in or not.** The wheel itself decides this:

| Paddle | Without pedals | With pedals |
|---|---|---|
| LB (upper left) | brake | button 5 |
| RB (upper right) | throttle | button 6 |
| LSB (lower left) | button 5 | sends nothing |
| RSB (lower right) | button 6 | sends nothing |

The wheel has a physical 720° / 900° rotation switch. In **ACC**, set *Steer Lock* to match the switch (900 or 720). If the force pulls the wrong way (the wheel runs off to one side instead of returning to center), toggle *Invert force* in MadCatzBridge **or** the game's invert-FFB option, but not both.

**Le Mans Ultimate:** turn on the invert force feedback option in the game, then restart FFB from the game.

**Menus that scroll on their own (Automobilista 2):** with the pedal released the Y axis sits at one end, and some games read it as "up" in their menus. Turn on *Menu-safe pedals* in the settings window: the throttle moves to the **Rz** axis (rebind it in game).

**Automobilista 2** (tested):

- Turn on *Menu-safe pedals* in MadCatzBridge before binding anything.
- AMS2 has no profile for this wheel: in *Control Scheme* use **Legacy / Legacy Wheels**, with *Separate* pedals.
- Bind steering to the X axis, throttle to Rz and brake to Z, then run *Calibrate Wheel*.
- In *Configuration*: *Steering Sensitivity* 90, and *Steering Deadzone*, *Speed Sensitivity* and *Controller Damping* at 0.
- In MadCatzBridge, set **Damper** to 0.
- A dead spot may remain when you start turning, after which the steering responds faster. See the [FAQ](docs/FAQ.md#automobilista-2-dead-zone-when-starting-to-turn).

### Tested games

| Game | Notes |
|---|---|
| Assetto Corsa | works |
| Assetto Corsa Competizione | works |
| Assetto Corsa EVO | works from version 1.0.4 |
| Automobilista 2 | needs the settings above |
| Le Mans Ultimate | invert FFB in the game, then restart FFB |

### Pedals

If the throttle or brake reach 100 % well before the end of travel, **recalibrate the wheel**. The wheel stores the pedal range in its own memory; if that range is wrong, the pedal saturates halfway. To recalibrate:

1. Close MadCatzBridge (right-click the icon → **Exit**) and unplug the wheel's USB cable, leaving it connected to power.
2. Hold **d-pad left + d-pad right + X** and, while holding them, plug the USB cable back in. The light above the Xbox button blinks.
3. Squeeze and release **all the paddles**, and **fully press and release** the throttle and brake, a couple of times each.
4. Press **View + Menu** to leave calibration mode.
5. Open MadCatzBridge and check in the window that the bars follow the whole pedal travel.

These steps are also in the settings window, under *How to calibrate the pedals*.

In the same window you can choose a **curve** for each pedal (from *Linear* to *Maximum*); a softer curve gives finer control at the start of the travel. The **dead zone** ignores sensor noise with the pedal released.

The bars show two readings:
- blue: what the game receives;
- orange: the actual pedal reading.

## Troubleshooting

- **Red icon "does not use the WinUSB driver"**: run `install.cmd` again.
- **"vJoy is in use by another program"**: close other vJoy feeders (for example another MadCatzBridge or vJoyFeeder).
- **No force**: open *MadCatzBridge (diagnostics)* from the Start menu, go on track and check that lines like `Constant #1: magnitude=...` appear.
- **Check the axes**: Win+R → `joy.cpl` → Mad Catz Racing Wheel → Properties.

More answers in the **[FAQ](docs/FAQ.md)**.

## Uninstall

Go to *Settings → Apps → MadCatzBridge*, or run `uninstall.cmd`. The uninstaller offers to give the wheel back to the original Windows driver. vJoy is not uninstalled automatically.

## Limitations

- Only tested with the Xbox One model `0738:4503`.
- Supported effects:
  - constant, ramp and periodic (sine, square, triangle and sawtooth);
  - spring and damper, computed on the wheel itself.
  - friction and inertia, envelopes, and spring center, dead band and saturation (computed on the PC).
- Custom effects are ignored.
- With the pedals plugged in, the LSB and RSB paddles send nothing (the wheel's own behaviour).
- While MadCatzBridge's WinUSB driver is installed, the wheel doesn't work with Windows' Xbox driver. Use the uninstaller to go back to the original driver.

## Building from source

Requirements: Windows, [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
dotnet build MadCatzBridge.sln -c Release   # app + research tools
.\build-release.ps1                          # dist\MadCatzBridge-vX.Y.Z.zip (+ -source.zip)
```

| Folder | Contents |
|---|---|
| [`src/MadCatzBridge/`](src/MadCatzBridge) | the tray app: vJoy bridge, FFB engine, settings window |
| [`src/Gip/`](src/Gip) | GIP protocol over WinUSB, and the wheel's USB IDs (`WheelIds.cs`) |
| [`installer/`](installer) | install / uninstall scripts |
| [`tools/`](tools) | research tools used to reverse-engineer the wheel |
| [`docs/`](docs) | [protocol notes](docs/PROTOCOL.md), [porting to other wheels](docs/PORTING.md), [FAQ](docs/FAQ.md) |

To set up a development environment (editor, vJoy, WinUSB, debug profiles, releases), follow **[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)**. See [CONTRIBUTING.md](CONTRIBUTING.md) to help out.

### Command-line options

| Option | Effect |
|---|---|
| `--console` | show a console with the live status |
| `--verbose` | log FFB effects as they arrive |
| `--raw` | log raw input bytes (to discover buttons) |
| `--paddles` | log every paddle press/release in ms (to detect bounces) |
| `--seconds N` | exit after N seconds |
| `--check` | check vJoy and the wheel, then exit |
| `--lang es\|en` | force the language |
| `--gain N`, `--damper N` | override force / damper (1 = 100 %) |
| `--no-invert` | don't invert the force |
| `--autostart on\|off` | enable/disable start with Windows |

### How it works

- The wheel speaks GIP, the Xbox One accessory protocol, documented by Microsoft at [aka.ms/gipdocs](https://aka.ms/gipdocs):
  - *H001861* describes wheels;
  - *H001443* describes the equation language.
- When the wheel connects, MadCatzBridge:
  1. powers it on (`0x05`);
  2. uploads a force equation (`0x0D`) and starts it (`0x0C`).
- The equation computes on the wheel:
  `force = mem[0] + position × mem[1] + velocity × mem[2]`
- MadCatzBridge mixes the DirectInput effects received by vJoy at ~500 Hz and updates `mem[0..2]` with message `0x0B`.

All the details are in [docs/PROTOCOL.md](docs/PROTOCOL.md). Have another Xbox wheel that PC games can't see? Read [docs/PORTING.md](docs/PORTING.md).

## Credits and disclaimer

- [vJoy](https://github.com/jshafer817/vJoy): virtual joystick.
- [Zadig / libwdi](https://github.com/pbatard/libwdi): WinUSB installation.
- Microsoft's GIP documentation.

Independent project, not affiliated with Mad Catz or Microsoft. Use at your own risk. Licensed under the [MIT License](LICENSE).
