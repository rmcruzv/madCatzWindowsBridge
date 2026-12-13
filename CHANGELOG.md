# Changelog

## 1.0.0

First public release.

- Mad Catz Force Feedback Racing Wheel for Xbox One (`0738:4503`) as a DirectInput wheel through vJoy.
- Force feedback: constant, ramp, periodic, spring and damper. Spring and damper run on the wheel itself.
- Tray app with auto-reconnect and a settings window:
  - live inputs;
  - force, damper and invert settings, with test buttons;
  - pedal curves and dead zone, plus pedal calibration instructions.
- Shows up in games as "Mad Catz Racing Wheel" (optional).
- One-click installer: .NET 8 runtime, vJoy, vJoy configuration, guided WinUSB driver install with Zadig, autostart. Uninstaller that can restore the original driver.
- Spanish and English.
- Diagnostics: `--console`, `--verbose`, `--raw`, `--paddles`, `--check`.
