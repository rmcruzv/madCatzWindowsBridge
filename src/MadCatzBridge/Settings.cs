using System.Text.Json;

/// <summary>User settings, stored in %APPDATA%\MadCatzBridge\settings.json.</summary>
public sealed class Settings
{
    public uint Device { get; set; } = 1;
    /// <summary>"auto" (Windows language), "es" or "en".</summary>
    public string Language { get; set; } = "auto";
    /// <summary>Show the vJoy device in games as "Mad Catz Racing Wheel" (see DeviceName).</summary>
    public bool RenameDevice { get; set; } = true;
    /// <summary>
    /// Throttle on the Rz axis and Y held at center. Some games (AMS2) use Y to move through their
    /// menus, so a released pedal on Y scrolls them nonstop.
    /// </summary>
    public bool MenuSafePedals { get; set; }
    /// <summary>Force multiplier (1 = 100 %).</summary>
    public float Gain { get; set; } = 1f;
    /// <summary>
    /// Inverts the force direction. Default true: DirectInput expresses the direction as where the
    /// force "comes from", and with this games (ACC, LMU) center the wheel correctly.
    /// </summary>
    public bool Invert { get; set; } = true;
    /// <summary>Scale of the damper requested by games (0 = no damper).</summary>
    public float Damper { get; set; } = 0.15f;
    /// <summary>Pedal response curve (exponent: 1 = linear, >1 = softer at the start).</summary>
    public float ThrottleCurve { get; set; } = 1f;
    public float BrakeCurve { get; set; } = 1f;
    /// <summary>Dead zone at the start of the pedals (0..0.2), for sensor noise at rest.</summary>
    public float PedalDeadzone { get; set; } = 0.02f;

    /// <summary>Raw pedal reading (0..65535) to 0..1 with dead zone and curve.</summary>
    public float MapPedal(ushort raw, float curve)
    {
        float v = raw / 65535f, dz = Math.Clamp(PedalDeadzone, 0f, 0.5f);
        v = Math.Clamp((v - dz) / (1f - dz), 0f, 1f);
        return MathF.Pow(v, Math.Clamp(curve, 0.2f, 5f));
    }

    /// <summary>true if settings.json did not exist yet (first run).</summary>
    [System.Text.Json.Serialization.JsonIgnore] public bool IsNew { get; private set; }

    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MadCatzBridge");
    static string FilePath => Path.Combine(Dir, "settings.json");
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { }
        return new Settings { IsNew = true };
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }
}
