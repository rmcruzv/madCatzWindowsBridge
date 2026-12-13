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
