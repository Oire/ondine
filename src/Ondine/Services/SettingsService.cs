using System.Text.Json;
using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Ui;
using Oire.Ondine.Utils;
using Serilog;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Services;

/// <summary>
/// Reads and writes <c>settings.json</c> in the data folder. It shows no interface: problems are logged, and
/// Ondine goes on with the defaults.
/// </summary>
/// <remarks>
/// A missing file gives the defaults, which are then written. A damaged file is kept as <c>settings.json.bak</c> and
/// replaced by the defaults. A file that exists but can't be read is never overwritten in that session. Settings that
/// weren't really read, damaged or unreadable, fail closed: the defaults with VPN protection on and no adapter chosen,
/// so nothing connects until the user chooses (see <see cref="ReadFailed"/>), since the file may have had it on. Saving
/// goes through a temporary file, so a crash while saving leaves the previous file whole. A section or value that's
/// null, out of range or unknown is put back to its default.
/// </remarks>
internal sealed class SettingsService {
    /// <summary>What a damaged file's copy is called: <c>settings.json.bak</c>.</summary>
    public const string BackupSuffix = ".bak";

    private readonly ILogger _logger;
    private readonly Lock _lock = new();
    private AppSettings _current = new();
    private bool _savesBlocked;
    private bool _readFailed;

    /// <param name="logger">Where problems are logged; Serilog's global logger when null.</param>
    public SettingsService(ILogger? logger = null) =>
        _logger = (logger ?? Log.Logger).ForContext<SettingsService>();

    /// <summary>The file to use instead of <c>%APPDATA%\Oire\Ondine\settings.json</c>; for tests.</summary>
    internal string? OverrideFilePath { get; init; }

    /// <summary>The settings file.</summary>
    public string FilePath => OverrideFilePath ?? App.SettingsFile;

    /// <summary>
    /// Whether <see cref="Load"/> found a settings file it couldn't use, damaged or unreadable: the settings in force
    /// are then <see cref="FailClosedDefaults"/>, and the user is told.
    /// </summary>
    public bool ReadFailed {
        get {
            lock (_lock) {
                return _readFailed;
            }
        }
    }

    /// <summary>The settings in force: the defaults until <see cref="Load"/> runs.</summary>
    public AppSettings Current {
        get {
            lock (_lock) {
                return _current;
            }
        }
    }

    /// <summary>
    /// Reads the settings file and puts what it holds in force. A missing file gives the defaults and writes
    /// them; a damaged one is kept as <c>settings.json.bak</c> and replaced by the defaults.
    /// </summary>
    /// <returns>The settings now in force.</returns>
    public AppSettings Load() {
        lock (_lock) {
            _savesBlocked = false;
            _readFailed = false;
            _current = Read();
            return _current;
        }
    }

    /// <summary>Writes <see cref="Current"/> to the settings file.</summary>
    /// <returns>Whether it was written; failures are logged.</returns>
    public bool Save() {
        lock (_lock) {
            return SaveLocked();
        }
    }

    /// <summary>
    /// Puts <paramref name="settings"/> in force and saves them. They stay in force even when saving fails.
    /// </summary>
    /// <returns>Whether they were written; failures are logged.</returns>
    public bool Update(AppSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);
        lock (_lock) {
            _current = Normalize(settings, _logger);
            return SaveLocked();
        }
    }

    /// <summary>
    /// The defaults with VPN protection on and no adapter chosen: what's in force when the file couldn't be used. The
    /// kill switch then blocks until the user chooses an adapter or turns it off, so a file that had it on never lets
    /// a torrent start without the VPN.
    /// </summary>
    internal static AppSettings FailClosedDefaults() => new() { Vpn = new VpnSettings { Enabled = true } };

    /// <summary>
    /// <paramref name="settings"/> with every null section or value, every number out of range and every enum
    /// value no member has put back to its default. Columns that are unknown or listed twice are dropped, and
    /// Name, which can't be hidden, is put first when it's missing.
    /// </summary>
    internal static AppSettings Normalize(AppSettings settings, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(settings);
        var fixes = new List<string>();
        var general = settings.General ?? Fixed(new GeneralSettings(), "general", fixes);
        var connection = settings.Connection ?? Fixed(new ConnectionSettings(), "connection", fixes);
        var goal = connection.SeedingGoal ?? Fixed(new SeedingGoalSettings(), "connection.seedingGoal", fixes);
        var view = settings.View ?? Fixed(new ViewSettings(), "view", fixes);
        var defaultGeneral = new GeneralSettings();
        var defaultConnection = new ConnectionSettings();
        var defaultGoal = new SeedingGoalSettings();

        var normalized = settings with {
            General = general with {
                Language = String.IsNullOrWhiteSpace(general.Language)
                    ? Fixed(GeneralSettings.SystemLanguage, "general.language", fixes)
                    : general.Language,
                DownloadFolder = String.IsNullOrWhiteSpace(general.DownloadFolder)
                    ? Fixed(defaultGeneral.DownloadFolder, "general.downloadFolder", fixes)
                    : general.DownloadFolder,
                // A hand-written null means no hotkey, as an empty one does.
                ShowHideHotkey = general.ShowHideHotkey ?? "",
            },
            Connection = connection with {
                Port = connection.Port is >= 0 and <= ConnectionSettings.MaximumPort
                    ? connection.Port
                    : Fixed(defaultConnection.Port, "connection.port", fixes),
                MaxConnections = connection.MaxConnections > 0
                    ? connection.MaxConnections
                    : Fixed(defaultConnection.MaxConnections, "connection.maxConnections", fixes),
                DownloadLimitKBps = NotNegative(connection.DownloadLimitKBps, "connection.downloadLimitKBps", fixes),
                UploadLimitKBps = NotNegative(connection.UploadLimitKBps, "connection.uploadLimitKBps", fixes),
                MaxActiveDownloads = NotNegative(connection.MaxActiveDownloads, "connection.maxActiveDownloads", fixes),
                MaxActiveSeeds = NotNegative(connection.MaxActiveSeeds, "connection.maxActiveSeeds", fixes),
                SeedingGoal = goal with {
                    Kind = Enum.IsDefined(goal.Kind)
                        ? goal.Kind
                        : Fixed(defaultGoal.Kind, "connection.seedingGoal.kind", fixes),
                    // The ranges the Settings page allows: a huge number of hours would overflow the seeding time.
                    Ratio = goal.Ratio is >= SeedingGoalSettings.MinimumRatio and <= SeedingGoalSettings.MaximumRatio
                        ? goal.Ratio
                        : Fixed(defaultGoal.Ratio, "connection.seedingGoal.ratio", fixes),
                    Hours = goal.Hours is >= SeedingGoalSettings.MinimumHours and <= SeedingGoalSettings.MaximumHours
                        ? goal.Hours
                        : Fixed(defaultGoal.Hours, "connection.seedingGoal.hours", fixes),
                },
            },
            Vpn = settings.Vpn ?? Fixed(new VpnSettings(), "vpn", fixes),
            Notifications = settings.Notifications ?? Fixed(new NotificationSettings(), "notifications", fixes),
            View = view with {
                Columns = NormalizeColumns(view.Columns, fixes),
                SortBy = view.SortBy is not { } sortBy || Enum.IsDefined(sortBy)
                    ? view.SortBy
                    : Fixed<ColumnId?>(null, "view.sortBy", fixes),
                SortDirection = Enum.IsDefined(view.SortDirection)
                    ? view.SortDirection
                    : Fixed(SortDirection.Ascending, "view.sortDirection", fixes),
                Filter = Enum.IsDefined(view.Filter) ? view.Filter : Fixed(ListFilter.All, "view.filter", fixes),
            },
        };

        if (fixes.Count > 0) {
            (logger ?? Log.Logger).Warning("Settings put back to their defaults: {Settings}", fixes);
        }

        return normalized;
    }

    /// <summary>The settings in the file, or the defaults when there's none or it can't be used.</summary>
    private AppSettings Read() {
        byte[] bytes;

        try {
            bytes = File.ReadAllBytes(FilePath);
        } catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException) {
            _logger.Information("No settings file at {Path}; writing the defaults", FilePath);
            _current = new AppSettings();
            SaveLocked();
            return _current;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            _logger.Error(ex,
                "Couldn't read the settings file {Path}; using the defaults with VPN protection on, and it won't be "
                + "overwritten", FilePath);
            _savesBlocked = true;
            _readFailed = true;
            return FailClosedDefaults();
        }

        AppSettings? read;

        try {
            read = JsonSerializer.Deserialize(bytes, SettingsJsonContext.Readable.AppSettings);
        } catch (JsonException ex) {
            _logger.Error(ex, "The settings file {Path} is damaged", FilePath);
            read = null;
        }

        if (read is null) {
            return ReplaceDamagedFile();
        }

        return Normalize(read, _logger);
    }

    /// <summary>
    /// Keeps the damaged file as <c>settings.json.bak</c> and writes <see cref="FailClosedDefaults"/> in its place.
    /// </summary>
    private AppSettings ReplaceDamagedFile() {
        var backup = FilePath + BackupSuffix;
        _current = FailClosedDefaults();
        _readFailed = true;

        try {
            File.Copy(FilePath, backup, overwrite: true);
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            _logger.Error(ex, "Couldn't keep the damaged settings file {Path} as {Backup}; it won't be overwritten",
                FilePath, backup);
            _savesBlocked = true;
            return _current;
        }

        _logger.Warning("The damaged settings file is kept as {Backup}, and the defaults with VPN protection on "
            + "replace it", backup);
        SaveLocked();
        return _current;
    }

    private bool SaveLocked() {
        if (_savesBlocked) {
            _logger.Warning("The settings weren't saved: {Path} couldn't be read, so it's left alone", FilePath);
            return false;
        }

        try {
            AtomicFile.Write(
                FilePath,
                JsonSerializer.SerializeToUtf8Bytes(_current, SettingsJsonContext.Readable.AppSettings)
            );
            return true;
        } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            _logger.Error(ex, "Couldn't save the settings to {Path}", FilePath);
            return false;
        }
    }

    private static IReadOnlyList<ColumnId> NormalizeColumns(IReadOnlyList<ColumnId>? columns, List<string> fixes) {
        if (columns is null) {
            return Fixed(ViewSettings.DefaultColumns, "view.columns", fixes);
        }

        var kept = columns.Where(Enum.IsDefined).Distinct().ToList();

        if (!kept.Contains(ColumnId.Name)) {
            kept.Insert(0, ColumnId.Name);
        }

        if (kept.SequenceEqual(columns)) {
            return columns;
        }

        fixes.Add("view.columns");
        return kept;
    }

    private static int NotNegative(int value, string name, List<string> fixes) =>
        value >= 0 ? value : Fixed(0, name, fixes);

    private static T Fixed<T>(T value, string name, List<string> fixes) {
        fixes.Add(name);
        return value;
    }
}
