# Contributing

Thanks for helping! Issues and pull requests are welcome in English or Spanish.

## Reporting a problem

Please include:
- Windows version, game, and MadCatzBridge version (shown in the settings window).
- What you expected and what happened.
- The log, `%LOCALAPPDATA%\MadCatzBridge\bridge.log`. For FFB problems, reproduce it with *MadCatzBridge (diagnostics)* from the Start menu first; that log has every effect the game sends.

## Building

Full setup guide (tools, vJoy, WinUSB, debugging, releases): **[docs/DEVELOPMENT.md](docs/DEVELOPMENT.md)**.

```powershell
dotnet build MadCatzBridge.sln -c Release   # app + tools
.\build-release.ps1                          # dist\MadCatzBridge-vX.Y.Z.zip (+ -source.zip)
```

Requires Windows and the .NET 8 SDK. To run the app from source, run `dotnet run --project src/MadCatzBridge -- --console --verbose`. You need vJoy and the WinUSB driver installed; the easiest way is to run `installer/install.cmd` once.

## Repository layout

```
src/
  Gip/              GIP over WinUSB: WinUsbDevice, GipSession, WheelIds (VID/PID)
  MadCatzBridge/    the tray app: Bridge (wheel → vJoy), FfbEngine (vJoy FFB → wheel),
                    SettingsForm, TrayApp, Settings, Loc (es/en), DeviceName, VJoy (P/Invoke)
tools/              research tools (see tools/README.md)
installer/          install / uninstall scripts (PowerShell, bilingual)
docs/               PROTOCOL.md, PORTING.md, FAQ
build-release.ps1   builds the release and source ZIPs
```

## Guidelines

- **User-facing text** goes through `L.T("español", "English")`, both languages inline. In the installer it's `T 'español' 'English'`.
- **Code comments and log messages** for developers are in English.
- **Keep the app small:** no new NuGet dependencies without a good reason. The release is a ~230 KB framework-dependent exe.
- **Test FFB changes** with `tools/FfbTest` and at least one real game. State in the PR what you tested.
- **Don't commit captures or logs that contain serial numbers or personal paths.**

## Ideas

- Other GIP wheels (see [docs/PORTING.md](docs/PORTING.md)) and a per-wheel profile table.
- Custom effects and effect start delay in `FfbEngine`.
- The unknown bytes 8–16 of the input report.
- A way to read the LSB / RSB paddles while the pedals are plugged in (the wheel sends nothing for them).
- A driverless route through Windows' `\\.\XboxGIP` interface, which would avoid Zadig.
- More translations: `Loc.cs` currently has only two languages.
