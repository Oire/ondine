namespace Oire.Ondine.Utils.Constants;

/// <summary>
/// Application-wide identity and path constants.
/// </summary>
/// <remarks>
/// Named <c>App</c> rather than <c>Application</c> on purpose: an <c>Application</c> here would
/// shadow <see cref="WxKit.Application"/> in every file that imports this namespace.
/// </remarks>
internal static class App {
    /// <summary>
    /// Product name. Drives the data folder, the file names and the gettext domain
    /// (<c>locale/&lt;code&gt;/Ondine.po</c>).
    /// </summary>
    public const string Name = "Ondine";
    public const string ManufacturerNameShort = "Oire";

    /// <summary>
    /// The AppUserModelID Windows knows Ondine by. Toasts need a Start-menu shortcut that carries
    /// it.
    /// </summary>
    public const string AppUserModelId = "Oire.Ondine";

    /// <summary>
    /// The Start-menu shortcut that carries <see cref="AppUserModelId"/>, relative to a Programs
    /// folder of the Start menu. The installer creates it.
    /// </summary>
    public const string ToastShortcutPath = @"Oire\Ondine.lnk";

    /// <summary>The source repository, linked from the About box.</summary>
    public const string RepoUrl = "https://github.com/Oire/ondine";

    /// <summary>The NetSparkle appcast the update checks read.</summary>
    public const string AppcastUrl = "https://ondine.oire.dev/appcast.xml";

    /// <summary>The name of the settings file in the data folder.</summary>
    public const string SettingsFileName = "settings.json";

    /// <summary>
    /// Where everything Ondine keeps lives: <c>%APPDATA%\Oire\Ondine</c>. There is no portable
    /// mode.
    /// </summary>
    public static readonly string DataFolder =
        DataFolderFor(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>The settings file, <c>%APPDATA%\Oire\Ondine\settings.json</c>.</summary>
    public static readonly string SettingsFile =
        SettingsFileFor(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));

    /// <summary>The data folder under a given application data folder.</summary>
    /// <param name="appData">The roaming application data folder, <c>%APPDATA%</c>.</param>
    internal static string DataFolderFor(string appData) => Path.Combine(appData, ManufacturerNameShort, Name);

    /// <summary>The settings file inside the data folder under a given application data folder.</summary>
    /// <param name="appData">The roaming application data folder, <c>%APPDATA%</c>.</param>
    internal static string SettingsFileFor(string appData) => Path.Combine(DataFolderFor(appData), SettingsFileName);
}
