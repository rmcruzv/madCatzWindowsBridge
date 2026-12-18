# Protocol notes

Everything MadCatzBridge knows about talking to the wheel, learned from Microsoft's GIP documentation and from USB captures with the tools in [`tools/`](../tools). Values marked **verified** were confirmed on the Mad Catz Force Feedback Racing Wheel for Xbox One (`0738:4503`).

Primary sources: Microsoft's GIP documentation, [aka.ms/gipdocs](https://aka.ms/gipdocs) (GIPDocumentation.zip):
- **H001861**: Xbox One racing wheel specification (input report, FFB messages).
- **H001443**: force feedback equation language (bytecode).
- The GIP core specification (framing, ACKs, chunking).

## Why WinUSB

On Windows the wheel binds to Microsoft's `xboxgip` / `dc1-controller` driver. Even so, none of the PC game APIs expose it (all **verified** with the tools):

| API | Result |
|---|---|
| DirectInput / XInput | not listed |
| Windows.Gaming.Input (`WheelProbe`) | not listed as `RacingWheel` |
| GameInput v4 (`GiProbe`) | skips the GIP "Wheel" class on PC |

So the wheel is switched to the generic **WinUSB** driver (Zadig) and the app speaks GIP itself. The wheel needs **no Xbox authentication** to work this way.

## Transport

- USB interface 0, interrupt endpoints: **IN `0x81`**, **OUT `0x01`**, 64-byte packets.
- Read one USB packet (64 bytes) at a time: with bigger buffers WinUSB may return several messages glued together.
- Zadig assigns a **random device interface GUID** on every install. Read it from the registry: `HKLM\SYSTEM\CurrentControlSet\Enum\USB\VID_xxxx&PID_xxxx\<instance>\Device Parameters\DeviceInterfaceGUIDs`. See `WinUsbDevice.FindWheelPaths`.

## GIP framing

```
byte 0   command
byte 1   options
byte 2   sequence (1..255, wraps skipping 0)
varint   payload length (7 bits per byte, bit 7 = more)
[varint  chunk offset / total length]   only if chunked
payload
```

The option bits:

| Bit | Meaning |
|---|---|
| `0x20` | system message |
| `0x10` | the sender wants an ACK |
| `0x80` | chunked message |
| `0x40` | first chunk; its "offset" field holds the total length |
| `0x0F` | client index |

**ACK** (command `0x01`, system), as sent by `GipSession.Ack`:

```
01 20 <seq> 09 | 00 <cmd> <0x20|opt&0x0F> <len lo> <len hi> 00 00 <remaining lo> <remaining hi>
```

**Chunked messages** (the descriptor, for example) **must be ACKed chunk by chunk**, or the wheel stops sending. An empty chunk marks the end.

## Start-up

| Step | Direction | Bytes | Notes |
|---|---|---|---|
| Announce | wheel → host | `02 20 ...` | sent when plugged in |
| Power on | host → wheel | `05 20 <seq> 01 00` | **verified**: this starts the wheel |
| Descriptor request | host → wheel | `04 20 <seq> 00` | answer is chunked; works as a ping |

If the wheel was already powered on, it sends nothing until an input changes. That is why `PowerOn()` sends power-on plus a descriptor request and waits for any reply.

## Input report `0x20` (17 bytes, **verified**)

| Byte | Content |
|---|---|
| 0 | bit 2 Menu, bit 3 View, bit 4 A, bit 5 B, bit 6 X, bit 7 Y (bits 0–1: sync/unused) |
| 1 | bits 0–3 d-pad up/down/left/right, bit 4 LB paddle, bit 5 RB paddle (LSB / RSB paddles when no pedals are plugged in) |
| 2–3 | steering, u16 LE: 0 = full left, 32767 = center, 65535 = full right |
| 4–5 | throttle, u16 LE, 0 = released |
| 6–7 | brake, u16 LE, 0 = released |
| 8–16 | at rest `00 00 00 00 00 84 03 FF C8`; meaning unknown (clutch / handbrake / angle fields in H001861) |

Notes:
- **D-pad:** byte 1 reads `0x0A` (down + right) at power-up until the d-pad is used once. The bridge ignores the d-pad until it has read `0` there.
- **Xbox button:** arrives as a separate message, command `0x07`; payload byte 0 is 1 while pressed.
- **Paddles (verified):** without pedals, LB / RB drive the brake / throttle fields (ramping to full scale) and LSB / RSB set byte 1 bits 4 / 5. With pedals, LB / RB set bits 4 / 5 and LSB / RSB change nothing in any message.
- **LED:** system message `0x0A` (`0A 20 seq 03 00 01 14` = on, brightness 0x14) turns on the light above the Xbox button; the bridge sends it after power on.
- **Rotation:** 900° or 720°, set by a physical switch on the wheel.

## Pedal calibration (stored on the wheel)

If a pedal reaches 65535 halfway through its travel, the range stored on the wheel is wrong. To recalibrate (**verified**):

1. Unplug USB, keeping power connected.
2. Hold d-pad left + d-pad right + X while plugging USB back in. The LED blinks.
3. Move every paddle, and fully press and release both pedals.
4. Press View + Menu to exit.

## Force feedback (H001861 + H001443)

The wheel does not take forces as plain values. It runs up to 16 small **equations** (bytecode programs) in its own loop. The host uploads an equation and then only writes **application memory** cells (32-bit floats) that the equation reads.

| Message | Payload | Purpose |
|---|---|---|
| `0x0A` type 0 | `00 00 00` | request static config / state (this wheel ignores it) |
| `0x0A` type 1 | `01 <deg lo> <deg hi>` | rotation angle |
| `0x0A` type 2 | `02 <level> 00` | FFB power level, 0..255 |
| `0x0B` | 10 × (`addr u16`, `value f32`), 60 bytes | write application memory; `addr 0xFFFF` = unused slot |
| `0x0C` | 8 bytes of 4-bit equation states (eq 0 = high nibble of byte 0) + loop state | 0 Unset, 1 Start, 2 Stop, 3 Pause, 4 Continue, F Ignore; loop state 0 normal, 1 pause, 2 forces off |
| `0x0D` | `index`, `total len u16`, `offset u16`, up to 48 code bytes (53 bytes) | upload equation code |
| `0x0E` | 56 bytes | loop control (undocumented; not used) |

### The equation MadCatzBridge uploads (eq 0, **verified**)

```
A0 00 50              MOV 0 As          ; select wheel axis
A0 14 00 53           MOV [0] Af+       ; force += mem[0]            (open-loop force)
12 54 14 01 53        MUL Ad [1] Af+    ; force += position × mem[1]  (spring)
12 55 14 02 53        MUL Av [2] Af+    ; force += velocity × mem[2]  (damper)
```

The result on the wheel is `force = mem[0] + position·mem[1] + velocity·mem[2]`. **Positive force = clockwise (right)**, verified with `mem[0] = ±0.3`.

- **Open-loop force:** `FfbEngine` mixes the constant, ramp and periodic effects at ~500 Hz into `mem[0]`.
- **Friction, inertia, and springs with dead band / saturation / unequal sides:** computed on the PC from the reported steering position and added to `mem[0]`.
- **Spring and damper:** they become `mem[1] = -k` and `mem[2] = -b`, so the wheel computes them locally, with no USB latency.
- **Updates:** memory is only re-sent when a value changes by more than 0.002.
- **On exit:** memory is set to zero and eq 0 to Unset.

## vJoy side

| Item | Details |
|---|---|
| Version and device | vJoy 2.1.9.1, device 1: axes X/Y/Z/Rz (Rz only for menu-safe pedals), 16 buttons, all FFB effects (`vJoyConfig 1 -f -a x y z rz -b 16 -e all`) |
| Signed values | vJoy 2.1.9 delivers them (-10000..10000) as unsigned 16-bit: −3000 arrives as 62536. `FfbEngine.S()` restores the sign. |
| Effect block index | vJoy gives every effect the same index (#1), so effects are stored per (index, type) |
| Direction | DirectInput expresses the direction as where the force comes **from**. With ACC and LMU the force has to be inverted, so `Invert = true` is the default. |
| Product name | DirectInput reads it from `HKCU\System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1234&PID_BEAD\OEMName`, which is how the device is renamed (`DeviceName.cs`) |
