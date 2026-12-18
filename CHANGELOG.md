# Changelog

## 1.0.4

- Tested with Assetto Corsa, Assetto Corsa Competizione, Assetto Corsa EVO, Automobilista 2 and Le Mans Ultimate.
- New option *Menu-safe pedals*: throttle on the Rz axis, for games whose menus scroll with a released pedal (AMS2). The installer adds Rz to vJoy.
- Docs: Le Mans Ultimate needs inverted force feedback in game.
- Fix: no force feedback in Assetto Corsa EVO (the constant force was never started).

## 1.0.3

- Fix: the settings of a new spring, damper or periodic effect could be applied to the previously created one, and two effects started together could leave one of them off.
- Force feedback: friction, inertia, envelopes (attack / fade), and spring center, dead band, saturation and unequal sides.
- Safety: a small guard process zeroes the wheel's force if the app is killed or crashes.
- Docs: the wheel's 720 / 900 degree switch.

## 1.0.2

- Installer: checks that the vJoy driver actually works and reinstalls vJoy if it does not.
- Installer: names the wheel as Zadig lists it.
- Removed the guessed LSB / RSB mapping (buttons 14 / 15), which the wheel never uses.
- Docs: how the four paddles behave with and without pedals.

## 1.0.1

- The light above the Xbox button turns on when the wheel connects.
- The Xbox button no longer stays "pressed" if the wheel disconnects while it is held.
- LSB / RSB mapped to buttons 14 / 15 (untested: byte 1 bits 6 / 7, as on an Xbox gamepad).
- FAQ: how to find unmapped buttons, and what intermittent disconnects / a flaky Xbox button mean (wiring).
- Build: SourceLink disabled so the .NET 8 SDK can build from the SHA-256 git repository.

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
