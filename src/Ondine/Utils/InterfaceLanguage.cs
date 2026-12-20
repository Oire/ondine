using System.Globalization;
using System.Runtime.InteropServices;
using Serilog;
using WxKit;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Utils;

/// <summary>
/// Puts the interface in a language: its catalogs, the direction windows are laid out in, and the culture
/// numbers and dates are written in. <c>Program</c> applies the setting at startup, and Settings again when
/// the language changes.
/// </summary>
/// <remarks>
/// Call it on the GUI thread, or before the application runs, and before creating the windows it should
/// apply to: a window's text and direction are set when it's made, so open windows keep theirs until they're
/// rebuilt.
/// </remarks>
internal static class InterfaceLanguage {
    // LOCALE_NAME_MAX_LENGTH, with the terminating null.
    private const int LocaleNameMaxLength = 85;

    /// <summary>
    /// The two-letter code of the language the interface is in, as <see cref="Apply"/> last returned it, never
    /// "System": the language of the user manual Help opens. English until a language is applied.
    /// </summary>
    public static string Current { get; internal set; } = LanguageList.English;

    /// <summary>
    /// Uses <paramref name="language"/>, a <see cref="Services.Configuration.GeneralSettings.Language"/>
    /// value: a supported code such as <c>fr</c>, or "System" for the language Windows prefers among those
    /// Ondine ships. A value Ondine doesn't ship counts as "System".
    /// </summary>
    /// <returns>The language the interface is in now, such as <c>fr</c>, or <c>en</c>.</returns>
    public static string Apply(string? language) {
        var requested = LanguageList.Resolve(language);

        // Translations.Use reads wxWidgets' own catalogs from the entry assembly, which in tests is the test
        // program, so both are read from the assembly that embeds them; otherwise this is what Use does. With no
        // Domain set, _ also looks in wxWidgets' catalog, as Use's translations don't.
        Translations translations = new(new EmbeddedTranslationsLoader(typeof(InterfaceLanguage).Assembly));

        try {
            translations.Language = requested;
            translations.AddStandardCatalog();

            if (!translations.AddCatalog(App.Name)) {
                Log.Warning("Interface language: no catalog for {Language}", requested ?? "the system's language");
            }
        } catch {
            translations.Dispose();
            throw;
        }

        Translations.Current = translations;

        // For the system's language, the loaded catalog says which it is. GetBestTranslation can't: it leaves
        // English out, as it has no catalog, so for a user who prefers English and then French it says French
        // while the interface is in English. No catalog loaded means English.
        var applied = requested
            ?? LanguageList.Resolve(translations.GetHeaderValue("Language", App.Name))
            ?? LanguageList.English;

        Current = applied;
        Application.LayoutDirection = LanguageInfo.Find(applied)?.LayoutDirection ?? LayoutDirection.LeftToRight;
        ApplyCulture(requested);

        Log.Information(
            "Interface language: setting={Setting} applied={Language} culture={Culture} direction={Direction}",
            language, applied, CultureInfo.CurrentCulture.Name, Application.LayoutDirection
        );

        return applied;
    }

    /// <summary>
    /// Writes numbers and dates in <paramref name="language"/>, or, for null, as Windows' own settings say,
    /// on this thread and every thread after it.
    /// </summary>
    private static void ApplyCulture(string? language) {
        CultureInfo culture;
        CultureInfo uiCulture;

        if (language is null) {
            culture = SystemCulture();
            uiCulture = SystemUICulture();
        } else {
            culture = CultureInfo.GetCultureInfo(language);
            uiCulture = culture;
        }

        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = uiCulture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = uiCulture;
    }

    /// <summary>
    /// The culture of the user's regional format settings. <see cref="CultureInfo.CurrentCulture"/> starts as
    /// this, but no longer is once a language has been applied, so Windows is asked.
    /// </summary>
    internal static CultureInfo SystemCulture() {
        try {
            var buffer = new char[LocaleNameMaxLength];
            var length = GetUserDefaultLocaleName(buffer, buffer.Length);

            if (length > 1) {
                return CultureInfo.GetCultureInfo(new string(buffer, 0, length - 1));
            }
        } catch (Exception ex) when (ex is CultureNotFoundException or DllNotFoundException or EntryPointNotFoundException) {
            Log.Warning(ex, "Interface language: the user's locale couldn't be read");
        }

        return CultureInfo.InstalledUICulture;
    }

    /// <summary>The culture of the user's Windows display language.</summary>
    internal static CultureInfo SystemUICulture() {
        try {
            return CultureInfo.GetCultureInfo(GetUserDefaultUILanguage());
        } catch (Exception ex) when (ex is CultureNotFoundException or DllNotFoundException or EntryPointNotFoundException) {
            Log.Warning(ex, "Interface language: the user's display language couldn't be read");
        }

        return CultureInfo.InstalledUICulture;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int GetUserDefaultLocaleName([Out] char[] localeName, int length);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern ushort GetUserDefaultUILanguage();
}
