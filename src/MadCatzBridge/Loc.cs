using System.Globalization;

/// <summary>
/// Minimal localization: every user-facing string is written inline in both languages,
/// <c>L.T("español", "English")</c>. Spanish is used when Windows' UI language is Spanish
/// (or the user picks it in settings); English otherwise.
/// </summary>
static class L
{
    public static bool Es { get; private set; }

    /// <param name="preference">"auto", "es" or "en".</param>
    public static void Init(string? preference) => Es = preference switch
    {
        "es" => true,
        "en" => false,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "es",
    };

    public static string T(string es, string en) => Es ? es : en;
}
