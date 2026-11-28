using Oire.Ondine.Utils;

namespace Oire.Ondine.Services;

/// <summary>
/// Finds the user manual Help, then User manual opens: <c>help\&lt;code&gt;\manual.html</c> next to the exe for
/// the interface language, then the English one.
/// </summary>
internal static class ManualLocator {
    /// <summary>The folder next to the exe that holds one folder per language.</summary>
    public const string HelpFolderName = "help";

    /// <summary>The manual's file name in each language's folder.</summary>
    public const string ManualFileName = "manual.html";

    /// <summary>
    /// The paths the manual is looked for at, in order and without repeats: for <c>fr</c>, <c>help\fr</c>, then
    /// <c>help\en</c>; for <c>en</c>, only <c>help\en</c>.
    /// </summary>
    /// <param name="appFolder">The folder ondine.exe is in.</param>
    /// <param name="languageCode">
    /// The two-letter code of the language the interface is in, as <see cref="InterfaceLanguage.Apply"/> returns
    /// it. Anything Ondine doesn't ship, "System" included, only finds the English manual.
    /// </param>
    public static IReadOnlyList<string> Candidates(string appFolder, string? languageCode) {
        ArgumentNullException.ThrowIfNull(appFolder);

        // Only a supported code becomes a folder name, so a stray value can't point outside help\.
        string?[] languages = [LanguageList.Resolve(languageCode), LanguageList.English];

        return languages
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(language => Path.Combine(appFolder, HelpFolderName, language, ManualFileName))
            .ToList();
    }

    /// <summary>
    /// The first of <see cref="Candidates"/> that <paramref name="exists"/> says is there (<see cref="File.Exists"/>
    /// when not given), or <see langword="null"/> when none is.
    /// </summary>
    public static string? Find(string appFolder, string? languageCode, Func<string, bool>? exists = null) {
        exists ??= File.Exists;

        return Candidates(appFolder, languageCode).FirstOrDefault(exists);
    }
}
