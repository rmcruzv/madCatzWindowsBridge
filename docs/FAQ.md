# FAQ

*[Leer en español](FAQ.es.md)*

### Why does the wheel need all this? It works on the Xbox.

Windows recognizes it as an Xbox accessory, but Microsoft never exposed Xbox One wheels to PC games: DirectInput, XInput, Windows.Gaming.Input and GameInput all ignore it. MadCatzBridge talks to it directly and creates a virtual wheel (vJoy) that games do understand.

### Is it safe? What does it change on my PC?

| What it changes | How to undo it |
|---|---|
| Installs **vJoy**, a well-known open-source virtual joystick | Settings → Apps → vJoy |
| Installs **.NET 8 Desktop Runtime** (Microsoft) if missing | Settings → Apps |
| Switches the wheel's driver to **WinUSB** with Zadig | The uninstaller offers to restore the original driver |
| Copies MadCatzBridge to `C:\Program Files\MadCatzBridge` and adds a Start menu entry (plus a startup entry, if you want) | The uninstaller removes them |

The app isn't code-signed, so SmartScreen may warn about it. The source is all here if you want to check or build it yourself.

### Will the wheel still work on my Xbox?

Yes. The driver change only affects this PC; the wheel itself is not modified. Pedal calibration is stored on the wheel, but that is the wheel's own feature and works the same on the console.

### Which games work?

Any game that supports DirectInput wheels with force feedback. Tested: **Assetto Corsa**, **Assetto Corsa Competizione**, **Assetto Corsa EVO** (from 1.0.4), **Automobilista 2** and **Le Mans Ultimate**. Others (rFactor 2, iRacing, BeamNG, KartKraft, Euro Truck Simulator 2, F1/DiRT…) should work the same; reports are welcome.

### The game doesn't list "Mad Catz Racing Wheel".

Look for **vJoy Device**. Some games read the name from the driver and not from the registry. Also restart the game after MadCatzBridge has run once.

### Force feedback pulls the wheel to one side instead of centering it.

The force direction is inverted. Toggle *Invert force* in MadCatzBridge **or** the game's invert-FFB option, but not both. Use the *Push left / right* buttons in the settings window to check the wheel turns the way it says.

### Force feedback is reversed in Le Mans Ultimate.

Turn on the invert force feedback option inside the game, then restart FFB from the game.

### The game's menus scroll on their own.

The throttle is on the Y axis, and released it sits at one end, which some games (Automobilista 2) read as a held direction. Turn on *Menu-safe pedals* in MadCatzBridge's settings and rebind the throttle (Rz axis). If the checkbox is greyed out, run the installer again to add the Rz axis to vJoy.

### Automobilista 2: dead zone when starting to turn.

The car barely responds at the start of a turn and then reacts faster. MadCatzBridge sends the steering to vJoy with no curve or dead zone, so check the game's settings. What has worked best:
- MadCatzBridge damper at 0;
- *Steering Deadzone* and *Speed Sensitivity* at 0;
- *Controller Damping* at 0 (it smooths the input and delays it);
- *Steering Sensitivity* at 90;
- run *Calibrate Wheel* again; if the on-screen wheel turns less than yours, hold a little less than 90° in that step (75–80°).

The on-screen wheel stops at each car's steering lock even though yours keeps turning. That is normal.

### The force is too weak / too strong / too vibrating.

- **Strength:** *Force* in the settings window (up to 150 %), plus the game's own FFB gain.
- **Feel:** *Damper* adds resistance and calms oscillations; lower it if the wheel feels heavy.
- **Clipping:** if the force feels flat at high loads, lower the game's gain.

### The pedals reach 100 % at half travel.

Recalibrate the wheel. The steps are in the README and in the app (*How to calibrate the pedals*).

### LSB / RSB don't work.

This is expected with the pedals plugged in: the wheel sends nothing for those two paddles, so no PC program can read them. Without pedals they work, as buttons 5 / 6, and the LB / RB paddles become brake and throttle. The full table is in the [README](../README.md).

### The Xbox button works only sometimes / the wheel disconnects on its own.

Usually a wiring problem inside the wheel: the cable that runs through the steering column flexes as you turn. Signs: the Xbox LED blinks briefly (the wheel restarts), the log shows "Waiting for the wheel..." followed by "Wheel connected.", and the pedals report random values. Check the power adapter, use a rear USB port without hubs, and turn the wheel slowly lock to lock to find the angle where it drops.

### The car shifts down twice / shifts on its own.

We measured the paddles: each press arrives exactly once, with no bounce. Check the game:
- shifting assists, such as auto-shift or downshift protection;
- duplicate bindings, for example "shift down" also on the d-pad;
- several controller profiles.

To log your paddle presses with millisecond timing, run `MadCatzBridge.exe --paddles --seconds 900` and play.

### It says "vJoy is in use by another program".

Another program is feeding vJoy device 1: another MadCatzBridge, vJoyFeeder, FreePIE, UCR… Close it, or use another vJoy device: configure it in vJoyConf (axes X/Y/Z, 13+ buttons, FFB) and set `"Device": N` in `settings.json`.

### After a Windows update / on another USB port the wheel isn't detected.

Run `install.cmd` again; it only redoes what's missing.

### Can I use it with another Xbox wheel?

Maybe, with code changes. See [PORTING.md](PORTING.md).

### Where are the settings and the log?

- Settings: `%APPDATA%\MadCatzBridge\settings.json`
- Log: `%LOCALAPPDATA%\MadCatzBridge\bridge.log`, also from the app via *Open log*.

For a detailed log, use *MadCatzBridge (diagnostics)* in the Start menu. Attach the log when you report a problem.
