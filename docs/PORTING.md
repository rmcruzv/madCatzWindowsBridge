# Porting to other Xbox One wheels

MadCatzBridge was written for one wheel, but most of it is generic. Every Xbox One / Series wheel speaks **GIP**, and Microsoft's wheel specification (H001861) defines a common input report and a common force feedback model. Another GIP wheel will probably work after small changes.

## Does your wheel need this?

Most Xbox wheels from the big brands already have **PC drivers** and don't need this project. Examples: Logitech G920/G923 Xbox, Thrustmaster TMX/TX/T248X/T128X, Fanatec. Install the manufacturer's driver first.

This project is for wheels that Windows sees as an Xbox accessory but **no PC game can use**. Signs of such a wheel:
- in Device Manager it shows under *Xbox Peripherals*, with the `xboxgip` / `dc1-controller` driver;
- it doesn't appear in `joy.cpl`;
- the manufacturer lists it as Xbox-only.

Examples are older Xbox One wheels from smaller brands, such as the Mad Catz this project was made for. Check the vendor's website first; we don't keep a verified list.

## What you need

- Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).
- [Zadig](https://zadig.akeo.ie/).
- Microsoft's GIP docs from [aka.ms/gipdocs](https://aka.ms/gipdocs): H001861 and H001443.
- The tools in [`tools/`](../tools). Their console output is in Spanish; the code is commented in English.

> Changing the driver is reversible: run `installer/uninstall.ps1` with the IDs updated, or remove the device and its `oemNN.inf` with `pnputil`. While the wheel uses WinUSB it won't work on Windows' Xbox driver.

## Steps

### 1. Find the IDs and switch to WinUSB

1. Find the wheel's USB VID and PID in Device Manager: *Details → Hardware Ids*, `USB\VID_xxxx&PID_yyyy`.
2. In Zadig, enable *Options → List All Devices*, pick that device and install **WinUSB**.

Some wheels show up as a composite device with several interfaces. GIP is normally interface 0.

### 2. Point the code at your wheel

- [`src/Gip/WheelIds.cs`](../src/Gip/WheelIds.cs): `Vid` and `Pid`.
- [`installer/install.ps1`](../installer/install.ps1) and [`uninstall.ps1`](../installer/uninstall.ps1): `$WheelVid` and `$WheelPid` at the top.

### 3. Talk to it: `GipProbe`

```powershell
dotnet run --project tools/GipProbe -- 20
```

`GipProbe` opens the wheel, sends power-on and a descriptor request, ACKs everything and logs all traffic to `captures/`. Turn the wheel and press buttons while it runs. Check:

- **Does the wheel answer power-on and send `0x20` input reports?** If yes, you're in luck.
- **Does it only send an announce (`0x02`) and then go quiet, or start an authentication exchange (command `0x06`)?** Then it needs Xbox **authentication**, which needs a licensed security chip on the host side. This project can't do that, and it's probably a dead end.

### 4. Map the inputs

Run the bridge in diagnostic mode:

```powershell
dotnet run --project src/MadCatzBridge -- --raw --seconds 60
```

It logs byte changes outside steering, throttle and brake. Press each button and note the byte and bit. Then update:

- `Bridge.ButtonMap` in [`src/MadCatzBridge/Bridge.cs`](../src/MadCatzBridge/Bridge.cs), as (vJoy button, byte, bit);
- `SettingsForm.Buttons`, for the live view;
- `WheelState.Parse` in [`src/Gip/GipSession.cs`](../src/Gip/GipSession.cs), if the axes are in different places or have a different size. H001861 also defines clutch and handbrake fields.

See [PROTOCOL.md](PROTOCOL.md) for the Mad Catz layout to compare against.

### 5. Force feedback: `FfbProbe`

If the wheel has a motor, test the equation path directly. **Let go of the wheel first.**

```powershell
dotnet run --project tools/FfbProbe -- listen 10
```

The `send` and `sweep` modes let you send raw `0x0A`–`0x0E` messages. The quickest test is to run the bridge (`--console --verbose`) together with `tools/FfbTest`, which acts like a DirectInput game and pushes +30 % then −30 %.

- **The wheel turns right on +30 %:** the H001443 equation path works and the rest of `FfbEngine` should just work.
- **It doesn't move:** compare its descriptor (captured by `GipProbe`) with H001861. It may use a different power level (`0x0A` type 2) or need a rotation angle (`0x0A` type 1).
- **It has no motor:** relax the FFB requirement in `Bridge.CheckVJoy` and don't call `_engine.Start()`.

### 6. Share it

Please open an issue or a pull request with:
- the wheel model and VID/PID;
- whether input and FFB work;
- the relevant parts of the captures.

**Remove the serial number from captures before posting.** It appears in device paths and in the descriptor.

If several wheels end up supported, the next step would be a table of `WheelProfile`s (IDs, button map, axis layout, FFB on/off) selected by VID/PID at runtime, instead of the constants used today. Contributions welcome.
