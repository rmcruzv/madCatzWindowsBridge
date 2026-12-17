/// <summary>
/// Force feedback calculations that run on the PC (no hardware or vJoy needed).
/// Positions, forces and coefficients are normalised to -1..1; positive = right.
/// </summary>
public static class FfbMath
{
    /// <summary>Wheel speed (in half-ranges per second) at which friction reaches full strength.</summary>
    public const float FrictionSpeed = 0.2f;
    /// <summary>Wheel acceleration (half-ranges per second²) at which inertia reaches full strength.</summary>
    public const float InertiaAccel = 6f;
    /// <summary>Friction and inertia react to the wheel over USB: kept moderate so it cannot oscillate.</summary>
    public const float FrictionScale = 0.5f, InertiaScale = 0.3f;

    /// <summary>
    /// Strength (always positive) of a constant, ramp or periodic effect at time t of its envelope:
    /// from attackLevel up/down to sustain, and from sustain to fadeLevel at the end of a finite effect.
    /// </summary>
    public static float Envelope(float sustain, float t, float duration, float attackLevel, float attackMs,
                                 float fadeLevel, float fadeMs)
    {
        if (attackMs > 0 && t < attackMs)
            return attackLevel + (sustain - attackLevel) * (t / attackMs);
        if (fadeMs > 0 && duration > 0 && t > duration - fadeMs)
        {
            float p = Math.Clamp((t - (duration - fadeMs)) / fadeMs, 0f, 1f);
            return sustain + (fadeLevel - sustain) * p;
        }
        return sustain;
    }

    /// <summary>
    /// DirectInput condition: force opposing the distance of <paramref name="metric"/> from
    /// center, with separate coefficients per side, dead band and saturation (0 = no limit).
    /// </summary>
    public static float Condition(float metric, float center, float posCoeff, float negCoeff,
                                  float posSat, float negSat, float deadBand)
    {
        float d = metric - center;
        if (MathF.Abs(d) <= deadBand) return 0f;
        bool pos = d > 0;
        float f = -(pos ? posCoeff : negCoeff) * (d - (pos ? deadBand : -deadBand));
        float sat = pos ? posSat : negSat;
        return sat > 0 ? Math.Clamp(f, -sat, sat) : f;
    }
}
