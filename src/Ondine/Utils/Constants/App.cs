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

    /// <summary>
    /// The Ed25519 public key the appcast and the downloaded installers are verified with: the contents of
    /// <c>keys/NetSparkle_Ed25519.pub</c>, base64 of 32 bytes. The private key beside it is never committed.
    /// </summary>
    /// <remarks>
    /// This is the <b>development</b> key, made with <c>netsparkle-generate-appcast --generate-keys --key-path keys</c>
    /// to try the release script and the update checks out. The real signing key is made once when releases are
    /// set up, backed up outside the repository and the machine, and its public key replaces this one before the
    /// first release: an installed copy only accepts updates signed with the key it was built with.
    /// </remarks>
    public const string UpdatePublicKey = "z7ItqWQmjPRtQV8nUNNL+u7eegU/cM4rYUmQzh37x/Q=";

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
