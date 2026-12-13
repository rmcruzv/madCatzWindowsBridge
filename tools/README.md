# Research tools

Small console programs used to reverse-engineer the wheel. They are **not** needed to use MadCatzBridge. They're kept for debugging and for porting to other wheels (see [docs/PORTING.md](../docs/PORTING.md)). Their console output is in Spanish.

Close MadCatzBridge before using the tools that open the wheel: only one program at a time can use it over WinUSB.

| Tool | Needs | What it does |
|---|---|---|
| **GipProbe** | WinUSB driver | Opens the wheel, sends power-on and a descriptor request, ACKs everything and logs all GIP traffic. `GipProbe [seconds] [--no-desc] [--no-power] [--ack-all]` |
| **FfbProbe** | WinUSB driver | Sends raw FFB messages (`0x0A`–`0x0E`) and watches the steering axis to detect motor movement. **Let go of the wheel.** `FfbProbe listen [s]`, `zeros`, `send <cmd> <opt> [hex bytes] [--pad] [--watch ms]`, `sweep <cmd> [--val XX] [--opt XX]` |
| **FfbTest** | vJoy + MadCatzBridge running | Acts like a DirectInput game: finds the vJoy wheel and plays a constant force of +30 % then −30 %. `FfbTest [magnitude 0..10000]` |
| **WheelProbe** | Microsoft driver | Checks whether Windows.Gaming.Input sees the wheel. `WheelProbe enum \| live [s] \| ffb` |
| **GiProbe** | Microsoft driver + `GameInputRedist.dll` | Checks whether GameInput v4 sees the wheel. Copy `GameInputRedist.dll` from Microsoft's GameInput redistributable (NuGet package `Microsoft.GameInput`) next to the project; it isn't included in this repo. `GiProbe info \| live [s] \| ffb` |

Run any of them with `dotnet run --project tools/<Tool> -- <args>`.

`GipProbe` and `FfbProbe` write their logs to `captures/` at the repository root, which git ignores. **Captures contain the wheel's serial number**, so don't post them unedited.
