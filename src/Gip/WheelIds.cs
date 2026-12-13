/// <summary>
/// USB identity of the supported wheel. To try another Xbox One (GIP) wheel, change these two
/// values (and the same ones at the top of installer/install.ps1 and uninstall.ps1).
/// See docs/PORTING.md.
/// </summary>
public static class WheelIds
{
    /// <summary>Mad Catz</summary>
    public const ushort Vid = 0x0738;
    /// <summary>Force Feedback Racing Wheel for Xbox One</summary>
    public const ushort Pid = 0x4503;

    /// <summary>"VID_0738&amp;PID_4503", as used in device instance IDs and paths.</summary>
    public static string UsbKey => $"VID_{Vid:X4}&PID_{Pid:X4}";
}
