using Microsoft.Win32;

/// <summary>
/// Name DirectInput games show for the vJoy device. DirectInput reads it from OEMName in the
/// joystick OEM key of the vJoy hardware ID (VID 1234, PID BEAD), so it can be changed per user
/// without touching the driver. Programs that read the HID product string (SDL, Raw Input)
/// still see "vJoy Device".
/// </summary>
static class DeviceName
{
    public const string Wheel = "Mad Catz Racing Wheel";
    public const string VJoyDefault = "vJoy Device";
    const string Key = @"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_1234&PID_BEAD";

    /// <summary>on: name it after the wheel; off: restore vJoy's name (only if we had changed it).</summary>
    public static void Apply(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(Key);
            var current = k.GetValue("OEMName") as string;
            if (on && current != Wheel) k.SetValue("OEMName", Wheel);
            else if (!on && current == Wheel) k.SetValue("OEMName", VJoyDefault);
        }
        catch (Exception e) { Program.Log("OEMName: " + e.Message); }
    }
}
