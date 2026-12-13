// WheelProbe: comprueba si Windows.Gaming.Input (WGI) entrega datos del volante Mad Catz.
// Uso:
//   WheelProbe enum            -> lista dispositivos que ve WGI
//   WheelProbe live [seg]      -> muestra ejes/botones en vivo (por defecto 20 s)
//   WheelProbe ffb             -> manda pulsos de fuerza constante izquierda/derecha
using System.Numerics;
using Windows.Gaming.Input;
using Windows.Gaming.Input.ForceFeedback;

var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "enum";

// WGI rellena sus listas de forma asíncrona: esperamos a que aparezcan dispositivos.
RawGameController.RawGameControllerAdded += (_, c) => { };
RacingWheel.RacingWheelAdded += (_, w) => { };
for (int i = 0; i < 30 && RawGameController.RawGameControllers.Count == 0; i++)
    await Task.Delay(100);
await Task.Delay(500);

var raws = RawGameController.RawGameControllers.ToList();
var wheels = RacingWheel.RacingWheels.ToList();
var pads = Gamepad.Gamepads.ToList();

Console.WriteLine($"RawGameControllers: {raws.Count}  RacingWheels: {wheels.Count}  Gamepads: {pads.Count}");
foreach (var r in raws)
{
    Console.WriteLine($"- Raw: '{r.DisplayName}' VID={r.HardwareVendorId:X4} PID={r.HardwareProductId:X4} " +
                      $"ejes={r.AxisCount} botones={r.ButtonCount} switches={r.SwitchCount} wireless={r.IsWireless}");
    foreach (var m in r.ForceFeedbackMotors)
        Console.WriteLine($"    FFB motor: ejes={m.SupportedAxes} enabled={m.IsEnabled} gain={m.MasterGain}");
    var asWheel = RacingWheel.FromGameController(r);
    Console.WriteLine($"    ¿Es RacingWheel?: {(asWheel != null ? "SÍ" : "no")}");
}
foreach (var w in wheels)
{
    Console.WriteLine($"- RacingWheel: maxAngle={w.MaxWheelAngle}° clutch={w.HasClutch} handbrake={w.HasHandbrake} " +
                      $"shifter={w.HasPatternShifter} (marchas={w.MaxPatternShifterGear}) FFB={(w.WheelMotor != null ? "SÍ" : "no")}");
    if (w.WheelMotor != null)
        Console.WriteLine($"    WheelMotor ejes={w.WheelMotor.SupportedAxes}");
}

if (mode == "live")
{
    int secs = args.Length > 1 && int.TryParse(args[1], out var s) ? s : 20;
    Console.WriteLine($"\nLectura en vivo durante {secs} s: gira el volante, pisa pedales, pulsa botones.");
    var end = DateTime.UtcNow.AddSeconds(secs);
    string last = "";
    while (DateTime.UtcNow < end)
    {
        var parts = new List<string>();
        foreach (var w in wheels)
        {
            var rd = w.GetCurrentReading();
            parts.Add($"WHEEL giro={rd.Wheel:+0.000;-0.000} acel={rd.Throttle:0.00} freno={rd.Brake:0.00} " +
                      $"embr={rd.Clutch:0.00} mano={rd.Handbrake:0.00} marcha={rd.PatternShifterGear} btn={rd.Buttons}");
        }
        foreach (var r in raws)
        {
            var axes = new double[r.AxisCount];
            var btns = new bool[r.ButtonCount];
            var sw = new GameControllerSwitchPosition[r.SwitchCount];
            r.GetCurrentReading(btns, sw, axes);
            var pressed = string.Join(",", btns.Select((b, i) => b ? i.ToString() : null).Where(x => x != null));
            parts.Add($"RAW ejes=[{string.Join(" ", axes.Select(a => a.ToString("0.000")))}] btn=[{pressed}] sw=[{string.Join(",", sw)}]");
        }
        var line = string.Join(" | ", parts);
        if (line != last) { Console.WriteLine(line); last = line; }
        await Task.Delay(50);
    }
}
else if (mode == "ffb")
{
    var motor = wheels.Select(w => w.WheelMotor).FirstOrDefault(m => m != null)
                ?? raws.SelectMany(r => r.ForceFeedbackMotors).FirstOrDefault();
    if (motor == null) { Console.WriteLine("\nNo hay motor de force feedback expuesto por WGI."); return; }

    Console.WriteLine("\nProbando FFB: fuerza constante izquierda, luego derecha (0.6 s cada una).");
    foreach (var dir in new[] { -1f, 1f })
    {
        var effect = new ConstantForceEffect();
        effect.SetParameters(new Vector3(dir * 0.6f, 0, 0), TimeSpan.FromMilliseconds(600));
        var res = await motor.LoadEffectAsync(effect);
        Console.WriteLine($"  LoadEffect({(dir < 0 ? "izq" : "der")}) -> {res}");
        if (res != ForceFeedbackLoadEffectResult.Succeeded) continue;
        effect.Start();
        await Task.Delay(800);
        effect.Stop();
        motor.TryUnloadEffectAsync(effect).AsTask().Wait();
    }
    Console.WriteLine("Fin de la prueba de FFB.");
}
