# Development environment

*[Leer en español](DEVELOPMENT.es.md)*

How to set up a PC to build, run, debug and release MadCatzBridge.

## 1. Requirements

| What | Why | Get it |
|---|---|---|
| Windows 10/11 x64 | WinUSB, vJoy and WinForms are Windows-only | — |
| **.NET 8 SDK** | builds everything | `winget install Microsoft.DotNet.SDK.8` |
| **Git** | source control | `winget install --id Git.Git -e` |
| An editor | | **Visual Studio 2022** (".NET desktop development" workload), **VS Code** + *C# Dev Kit*, or **JetBrains Rider** |
| **vJoy 2.1.9.1**, device 1 configured | the app feeds it | installed by `installer/install.cmd` |
| **WinUSB driver** on the wheel | the app talks to the wheel through it | installed by `installer/install.cmd` (Zadig) |
| The wheel | to test for real | — |

The easiest way to get vJoy and the driver is to install the release once: run `installer\install.cmd` from the repo, or from a release ZIP. Since you will run the app from source, you can answer **No** to "start with Windows".

The [Microsoft GIP documentation](https://aka.ms/gipdocs) (H001861 wheels, H001443 equations) is worth downloading if you touch the protocol.

## 2. Get the code and build

```powershell
git clone https://github.com/rmcruzv/madCatzWindowsBridge.git
cd madCatzWindowsBridge
dotnet build MadCatzBridge.sln -c Debug
```

`MadCatzBridge.sln` contains the app (`src/MadCatzBridge`) and the research tools (`tools/*`). There are no external dependencies besides one NuGet package used by `tools/FfbTest` (SharpDX.DirectInput), which is restored automatically.

## 3. Run and debug

**Only one program can own the wheel and vJoy device 1 at a time.** Exit the installed MadCatzBridge (tray icon → Exit) before running from source. Otherwise you'll get "vJoy is in use by another program", or the wheel won't open.

### From the command line

```powershell
dotnet run --project src/MadCatzBridge                          # tray app
dotnet run --project src/MadCatzBridge -- --console --verbose   # console + FFB log
dotnet run --project src/MadCatzBridge -- --raw --seconds 60    # raw input bytes
```

All options are listed in the [README](../README.md#command-line-options).

### From an IDE

`src/MadCatzBridge/Properties/launchSettings.json` defines ready-made debug profiles: *Tray app*, *Console (verbose FFB)*, *Console (raw input bytes)*, *Console (paddle timing)*, *Check setup*, and the app in English or Spanish. Pick one in Visual Studio's or Rider's run dropdown, or in VS Code's C# Dev Kit, and press F5.

Debugging tips:
- **Breakpoints and FFB:** a breakpoint in the FFB path stops the ~500 Hz update loop. The wheel then holds the last force it got, so **let go of the wheel** before pausing.
- **First run:** settings live in `%APPDATA%\MadCatzBridge\settings.json`. Delete it to see the first-run behavior (the settings window opens).
- **Log file:** `%LOCALAPPDATA%\MadCatzBridge\bridge.log`. Console mode prints the same lines.

### Testing force feedback without a game

With the app running (any mode), run:

```powershell
dotnet run --project tools/FfbTest
```

It behaves like a DirectInput game: +30 % for 1 s (the wheel turns right) and then −30 %. The *Push left / right* buttons in the settings window test the GIP path alone, without vJoy.

## 4. Where things are

| Area | File |
|---|---|
| Wheel USB IDs | `src/Gip/WheelIds.cs` |
| WinUSB access | `src/Gip/WinUsbDevice.cs` |
| GIP framing, ACKs, input parsing, FFB messages | `src/Gip/GipSession.cs` |
| Main loop: vJoy checks, reconnect, axis/button mapping | `src/MadCatzBridge/Bridge.cs` (`ButtonMap`, `Run`) |
| vJoy FFB effects → wheel equation memory | `src/MadCatzBridge/FfbEngine.cs` |
| Tray icon and menu | `src/MadCatzBridge/TrayApp.cs` |
| Settings window | `src/MadCatzBridge/SettingsForm.cs` |
| Saved settings | `src/MadCatzBridge/Settings.cs` |
| Translations | `src/MadCatzBridge/Loc.cs` + inline `L.T("es", "en")` |
| Name shown in games | `src/MadCatzBridge/DeviceName.cs` |
| vJoy P/Invoke | `src/MadCatzBridge/VJoy.cs` (loads `vJoyInterface.dll` from the vJoy install folder) |
| Installer | `installer/install.ps1`, `uninstall.ps1` (bilingual via `T 'es' 'en'`) |

Background on the protocol is in [PROTOCOL.md](PROTOCOL.md). For other wheels, see [PORTING.md](PORTING.md).

## 5. Conventions

- **User-facing text:** always both languages, `L.T("Texto en español", "English text")`. The language comes from Windows, or from `Settings.Language` / `--lang`.
- **Comments and developer logs:** English.
- **Settings:** new settings go in `Settings.cs` with a safe default. Old `settings.json` files keep working because missing properties take the default.
- **Dependencies:** keep the app dependency-free. The release is a ~230 KB framework-dependent exe.

## 6. Making a release

1. Bump `<Version>` in `src/MadCatzBridge/MadCatzBridge.csproj` and add an entry to `CHANGELOG.md`.
2. Run `.\build-release.ps1`. It creates:
   - `dist\MadCatzBridge-vX.Y.Z.zip`: what users download (exe, installer, READMEs, FAQ, license);
   - `dist\MadCatzBridge-vX.Y.Z-source.zip`: a source snapshot;
   - `dist\instalador\`: the extracted ZIP, to test the installer on your PC.
3. Test with `dist\instalador\install.cmd`: install, use the wheel in a game, uninstall.
4. Commit, tag (`git tag vX.Y.Z`), push, and create a GitHub Release with the ZIP attached.

`dist/` is ignored by git, so never commit build output.

## 7. Before you push

- Don't commit captures, logs or screenshots that show the wheel's **serial number** or your user folder. `captures/` and `*.log` are already in `.gitignore`.
- Don't commit `GameInputRedist.dll`: it's Microsoft's, see [tools/README.md](../tools/README.md).
- Run `dotnet build MadCatzBridge.sln -c Release` and make sure it builds with 0 errors.
