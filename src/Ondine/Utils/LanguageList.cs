using System.Globalization;
using Oire.Ondine.Services.Configuration;
using WxKit;

namespace Oire.Ondine.Utils;

/// <summary>
/// The interface languages Ondine ships, each named in itself, so a user who can't read the current language
/// still finds theirs.
/// </summary>
/// <remarks>
/// Adding a language touches this list, a <c>WxKitCatalog</c> item and <c>SatelliteResourceLanguages</c> in
/// <c>Ondine.csproj</c>, and its catalog, <c>locale/&lt;code&gt;/Ondine.po</c> (see <c>locale/README.md</c>).
/// </remarks>
internal static class LanguageList {
    /// <summary>The language the strings are written in, which has no catalog.</summary>
    public const string English = "en";

    /// <summary>Every interface language, in the order a language picker lists them.</summary>
    public static readonly IReadOnlyList<string> SupportedCodes = [English, "ru", "uk", "fr", "he", "de"];

    /// <summary>The languages that have a catalog: every supported one except English.</summary>
    public static IEnumerable<string> TranslatedCodes => SupportedCodes.Where(code => code != English);

    /// <summary>
    /// The supported language a <see cref="GeneralSettings.Language"/> value names, or null for the system's
    /// language: for <see cref="GeneralSettings.SystemLanguage"/>, an empty value, or a language Ondine
    /// doesn't ship. A regional value such as <c>ru-RU</c> or <c>pt_BR</c> stands for its language.
    /// </summary>
    public static string? Resolve(string? setting) {
        if (String.IsNullOrWhiteSpace(setting)
            || setting.Equals(GeneralSettings.SystemLanguage, StringComparison.OrdinalIgnoreCase)) {
            return null;
        }

        var language = setting.Trim().Split('-', '_')[0];

        return SupportedCodes.FirstOrDefault(code => code.Equals(language, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// A language's name in that language, with a capital first letter: <c>Русский</c>, <c>Français</c>. A
    /// language wxWidgets doesn't know keeps its code. Call it on the GUI thread, or before the application
    /// runs.
    /// </summary>
    public static string NativeName(string code) {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);

        var name = LanguageInfo.Find(code)?.NativeName;

        if (String.IsNullOrEmpty(name)) {
            return code;
        }

        var culture = CultureFor(code);

        return String.Concat(name[..1].ToUpper(culture), name[1..]);
    }

    private static CultureInfo CultureFor(string code) {
        try {
            return CultureInfo.GetCultureInfo(code);
        } catch (CultureNotFoundException) {
            return CultureInfo.InvariantCulture;
        }
    }
}
