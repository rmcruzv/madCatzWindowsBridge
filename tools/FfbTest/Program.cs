// FfbTest: hace lo mismo que un juego DirectInput: busca el volante vJoy y le manda
// fuerza constante +30 % (derecha) y luego -30 % (izquierda), 1 s cada una.
// Uso: FfbTest [magnitud 0..10000, por defecto 3000]
using System.Runtime.InteropServices;
using SharpDX.DirectInput;

int mag = args.Length > 0 && int.TryParse(args[0], out var m) ? m : 3000;
var di = new DirectInput();
var inst = di.GetDevices(DeviceClass.GameControl, DeviceEnumerationFlags.ForceFeedback)
             .FirstOrDefault(d => d.ProductName.Contains("vJoy", StringComparison.OrdinalIgnoreCase)
                                 || d.ProductName.Contains("Mad Catz", StringComparison.OrdinalIgnoreCase)); // renamed by MadCatzBridge
if (inst == null) { Console.WriteLine("No encontré un dispositivo vJoy con force feedback en DirectInput."); return 1; }
Console.WriteLine($"DirectInput: '{inst.ProductName}' ({inst.InstanceGuid})");

var joy = new Joystick(di, inst.InstanceGuid);
// DirectInput exige una ventana propia de nivel superior; se crea una oculta.
var hwnd = CreateWindowExW(0, "STATIC", "FfbTest", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
joy.SetCooperativeLevel(hwnd, CooperativeLevel.Exclusive | CooperativeLevel.Background);
joy.Properties.AutoCenter = false;
joy.Acquire();
Console.WriteLine($"Efectos soportados: {string.Join(", ", joy.GetEffects().Select(e => e.Name))}");

var axes = new[] { (int)JoystickOffset.X };

EffectParameters Params(TypeSpecificParameters specific, int ms, Envelope? envelope = null) => new()
{
    Flags = EffectFlags.Cartesian | EffectFlags.ObjectOffsets, Duration = ms * 1000, Gain = 10000,
    TriggerButton = -1, Axes = axes, Directions = new[] { 1 }, Parameters = specific, Envelope = envelope,
};
ConditionSet Cond(int center, int coeff, int sat, int dead) => new()
{
    Conditions = new[] { new Condition { Offset = center, PositiveCoefficient = coeff, NegativeCoefficient = coeff,
                                         PositiveSaturation = sat, NegativeSaturation = sat, DeadBand = dead } },
};
// "FfbTest evo": the order Assetto Corsa EVO uses (both effects created first, started later,
// each one right after its own parameter update).
if (args.Contains("evo"))
{
    var push = Params(new ConstantForce { Magnitude = 0 }, 8000);
    var damp = Params(Cond(0, 5000, 10000, 0), 8000);
    using var constant = new Effect(joy, EffectGuid.ConstantForce, push);
    using var damper = new Effect(joy, EffectGuid.Damper, damp);
    Thread.Sleep(1000);
    push.Parameters = new ConstantForce { Magnitude = 100 };
    constant.SetParameters(push, EffectParameterFlags.TypeSpecificParameters);
    constant.Start(1, EffectPlayFlags.NoDownload);
    damp.Parameters = Cond(0, 1600, 10000, 0); // EVO changes it before starting
    damper.SetParameters(damp, EffectParameterFlags.TypeSpecificParameters);
    damper.Start(1, EffectPlayFlags.NoDownload);
    for (int i = 0; i < 10; i++)
    {
        Thread.Sleep(300);
        push.Parameters = new ConstantForce { Magnitude = 500 + i * 100 };
        constant.SetParameters(push, EffectParameterFlags.TypeSpecificParameters);
    }
    joy.Unacquire();
    return 0;
}
// "FfbTest hold": a steady push for 8 s (to check that the force stops if the app is killed).
if (args.Contains("hold"))
{
    using var fx = new Effect(joy, EffectGuid.ConstantForce, Params(new ConstantForce { Magnitude = 2000 }, 8000));
    fx.Start(1, EffectPlayFlags.None);
    Thread.Sleep(8000);
    fx.Stop();
    joy.Unacquire();
    return 0;
}
// "FfbTest effects": envelope, conditions and two effects at once. Run MadCatzBridge with --verbose to see them.
if (args.Contains("effects"))
{
    void Play(string name, Guid guid, EffectParameters p, int ms)
    {
        Console.WriteLine(name);
        using var fx = new Effect(joy, guid, p);
        fx.Start(1, EffectPlayFlags.None);
        Thread.Sleep(ms);
        fx.Stop();
        Thread.Sleep(500);
    }
    Play("1. Constante 30% con entrada y salida de 1 s", EffectGuid.ConstantForce,
         Params(new ConstantForce { Magnitude = 3000 }, 3000, new Envelope { AttackTime = 1_000_000, FadeTime = 1_000_000 }), 3200);
    Play("2. Muelle al centro 4 s: gira el volante", EffectGuid.Spring, Params(Cond(0, 6000, 10000, 0), 4000), 4200);
    Play("3. Muelle descentrado, zona muerta y saturación 4 s", EffectGuid.Spring, Params(Cond(2000, 8000, 3000, 1000), 4000), 4200);
    Play("4. Fricción 5 s: gira el volante", EffectGuid.Friction, Params(Cond(0, 8000, 10000, 0), 5000), 5200);
    Play("5. Inercia 5 s: gira el volante de golpe", EffectGuid.Inertia, Params(Cond(0, 8000, 10000, 0), 5000), 5200);
    Console.WriteLine("6. Muelle + constante a la vez; se detiene solo la constante (el muelle debe seguir)");
    using (var spring = new Effect(joy, EffectGuid.Spring, Params(Cond(0, 6000, 10000, 0), 8000)))
    using (var push = new Effect(joy, EffectGuid.ConstantForce, Params(new ConstantForce { Magnitude = 2000 }, 8000)))
    {
        spring.Start(1, EffectPlayFlags.None);
        push.Start(1, EffectPlayFlags.None);
        Thread.Sleep(2000);
        push.Stop();
        Thread.Sleep(4000);
        spring.Stop();
    }
    joy.Unacquire();
    Console.WriteLine("Fin.");
    return 0;
}

foreach (var dir in new[] { 1, -1 })
{
    var p = new EffectParameters
    {
        Flags = EffectFlags.Cartesian | EffectFlags.ObjectOffsets,
        Duration = 1_000_000,          // µs
        Gain = 10000,
        SamplePeriod = 0,
        TriggerButton = -1,
        TriggerRepeatInterval = 0,
        StartDelay = 0,
        Axes = axes,
        Directions = new[] { 1 },                              // un solo eje: el signo va en la magnitud
        Parameters = new ConstantForce { Magnitude = mag * dir },
    };
    Console.WriteLine($"Fuerza constante {(dir > 0 ? "+" : "-")}{mag / 100}% durante 1 s...");
    using var eff = new Effect(joy, EffectGuid.ConstantForce, p);
    eff.Start(1, EffectPlayFlags.None);
    Thread.Sleep(1300);
    eff.Stop();
}
joy.Unacquire();
Console.WriteLine("Fin.");
return 0;

[DllImport("user32.dll", CharSet = CharSet.Unicode)]
static extern IntPtr CreateWindowExW(int exStyle, string cls, string name, int style, int x, int y, int w, int h,
                                     IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
