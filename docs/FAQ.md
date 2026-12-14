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

Any game that supports DirectInput wheels with force feedback. Tested: **Assetto Corsa Competizione** and **Le Mans Ultimate**. Others (Assetto Corsa, rFactor 2, AMS2, iRacing, BeamNG, Euro Truck Simulator 2, F1/DiRT…) should work the same way; reports are welcome.

### The game doesn't list "Mad Catz Racing Wheel".

Look for **vJoy Device**. Some games read the name from the driver and not from the registry. Also restart the game after MadCatzBridge has run once.

### Force feedback pulls the wheel to one side instead of centering it.

The force direction is inverted. Toggle *Invert force* in MadCatzBridge **or** the game's invert-FFB option, but not both. Use the *Push left / right* buttons in the settings window to check the wheel turns the way it says.

### The force is too weak / too strong / too vibrating.

- **Strength:** *Force* in the settings window (up to 150 %), plus the game's own FFB gain.
- **Feel:** *Damper* adds resistance and calms oscillations; lower it if the wheel feels heavy.
- **Clipping:** if the force feels flat at high loads, lower the game's gain.

### The pedals reach 100 % at half travel.

Recalibrate the wheel. The steps are in the README and in the app (*How to calibrate the pedals*).

### LSB / RSB don't work.

They are **untested**: on the wheel used to develop this they sent nothing (that wheel has a repaired wiring harness, so it is most likely a hardware fault). They are mapped to vJoy buttons 14 / 15, at byte 1 bits 6 / 7 of the input report, where an Xbox One gamepad reports its stick clicks.

If they don't respond on your wheel:
1. Open the settings window and press LSB / RSB. An unmapped bit shows in the *Buttons* line as `?byte.bit?` (for example `?0.1?`).
2. Or close MadCatzBridge, run `MadCatzBridge.exe --raw --seconds 20` (or the `GipProbe` tool), press them and look at `%LOCALAPPDATA%\MadCatzBridge\bridge.log` for button bits or `message 0x..` lines.
3. Put the byte and bit you found in `ButtonMap` (`src/MadCatzBridge/Bridge.cs`) and `Buttons` (`SettingsForm.cs`), or open an issue with the log so we can do it.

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
