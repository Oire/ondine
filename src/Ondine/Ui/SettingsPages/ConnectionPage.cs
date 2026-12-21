using System.Globalization;
using Oire.Ondine.Engine;
using Oire.Ondine.Services.Configuration;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// The Connection page of Settings: the port, the connections, the speed limits, the active-torrent limits, pausing
/// on metered networks, and the seeding goal. The numbers are typed in plain fields, and a value out of range is
/// refused with a message that names the field and the values it takes.
/// </summary>
internal sealed class ConnectionPage: Panel {
    /// <summary>The most connections Ondine allows at once.</summary>
    public const int MaximumConnections = 10_000;

    /// <summary>The highest speed limit, in KB/s: about a gigabyte a second.</summary>
    public const int MaximumLimit = 1_000_000;

    /// <summary>The most torrents that can be set to download, or seed, at once.</summary>
    public const int MaximumActive = 1_000;

    /// <summary>The lowest and highest ratio a torrent can stop at.</summary>
    public const double MinimumRatio = SeedingGoalSettings.MinimumRatio;

    /// <inheritdoc cref="MinimumRatio"/>
    public const double MaximumRatio = SeedingGoalSettings.MaximumRatio;

    /// <summary>The fewest and most hours a torrent can seed for.</summary>
    public const double MinimumHours = SeedingGoalSettings.MinimumHours;

    /// <inheritdoc cref="MinimumHours"/>
    public const double MaximumHours = SeedingGoalSettings.MaximumHours;

    /// <summary>The seeding goals in the order the choice lists them.</summary>
    private static readonly SeedingGoalKind[] Goals = [
        SeedingGoalKind.Never,
        SeedingGoalKind.Ratio,
        SeedingGoalKind.SeedingTime,
    ];

    /// <param name="parent">The dialog's notebook.</param>
    /// <param name="settings">The Connection settings to show.</param>
    public ConnectionPage(Window parent, ConnectionSettings settings) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);
        var column = new BoxSizer(Orientation.Vertical);

        var form = PageLayout.Form(this);
        Port = PageLayout.AddTextField(this, form, _("Incoming &port (0 picks one at random):"),
            Whole(settings.Port), 6);
        MaxConnections = PageLayout.AddTextField(this, form, _("Maximum &connections:"),
            Whole(settings.MaxConnections), 6);
        DownloadLimit = PageLayout.AddTextField(this, form, _("&Download limit in KB/s (0 for no limit):"),
            Whole(settings.DownloadLimitKBps), 8);
        UploadLimit = PageLayout.AddTextField(this, form, _("&Upload limit in KB/s (0 for no limit):"),
            Whole(settings.UploadLimitKBps), 8);
        MaxActiveDownloads = PageLayout.AddTextField(this, form, _("Maximum active down&loads (0 for no limit):"),
            Whole(settings.MaxActiveDownloads), 6);
        MaxActiveSeeds = PageLayout.AddTextField(this, form, _("Maximum active &seeds (0 for no limit):"),
            Whole(settings.MaxActiveSeeds), 6);
        PageLayout.Add(column, this, form);
        PageLayout.Add(column, PageLayout.Note(this, _("Torrents over these limits wait as Queued."),
            MaxActiveDownloads, MaxActiveSeeds));

        PauseOnMetered = PageLayout.CheckBox(this, _("Pause on &metered networks"), settings.PauseOnMetered);
        PageLayout.Add(column, PauseOnMetered);
        PageLayout.Add(column, PageLayout.Note(this, _("You can still resume a paused torrent by hand."),
            PauseOnMetered));

        var goal = settings.SeedingGoal ?? new SeedingGoalSettings();
        var goalForm = PageLayout.Form(this);
        SeedingGoal = PageLayout.AddChoice(this, goalForm, _("Seeding &goal:"), [
            _("Keep seeding"),
            _("Stop at a ratio"),
            _("Stop after seeding for a number of hours"),
        ]);
        SeedingGoal.SelectedIndex = Math.Max(Array.IndexOf(Goals, goal.Kind), 0);
        SeedingGoal.SelectionChanged += (_, _) => EnableGoalFields();
        Ratio = PageLayout.AddTextField(this, goalForm, _("Stop at &ratio:"), Number(goal.Ratio), 6);
        Hours = PageLayout.AddTextField(this, goalForm, _("Stop after this many &hours:"), Number(goal.Hours), 6);
        PageLayout.Add(column, this, goalForm);
        PageLayout.Add(column, PageLayout.Note(this,
            _("When a torrent reaches its goal, it stops seeding and shows as Paused."), SeedingGoal));
        EnableGoalFields();

        PageLayout.Finish(this, column);
    }

    internal TextCtrl Port { get; }

    internal TextCtrl MaxConnections { get; }

    internal TextCtrl DownloadLimit { get; }

    internal TextCtrl UploadLimit { get; }

    internal TextCtrl MaxActiveDownloads { get; }

    internal TextCtrl MaxActiveSeeds { get; }

    internal CheckBox PauseOnMetered { get; }

    internal Choice SeedingGoal { get; }

    internal TextCtrl Ratio { get; }

    internal TextCtrl Hours { get; }

    /// <summary>The seeding goal chosen.</summary>
    public SeedingGoalKind GoalKind => Goals[Math.Clamp(SeedingGoal.SelectedIndex, 0, Goals.Length - 1)];

    /// <summary>What's wrong with the page, or null when it can be saved: the first field out of range.</summary>
    public FieldError? Check() =>
        CheckWhole(Port, 0, ConnectionSettings.MaximumPort,
            _("The port must be a whole number from {0} to {1}.", Whole(0), Whole(ConnectionSettings.MaximumPort)))
        ?? CheckWhole(MaxConnections, 1, MaximumConnections,
            _("Maximum connections must be a whole number from {0} to {1}.", Whole(1), Whole(MaximumConnections)))
        ?? CheckWhole(DownloadLimit, 0, MaximumLimit,
            _("The download limit must be a whole number of KB/s from {0} to {1}.", Whole(0), Whole(MaximumLimit)))
        ?? CheckWhole(UploadLimit, 0, MaximumLimit,
            _("The upload limit must be a whole number of KB/s from {0} to {1}.", Whole(0), Whole(MaximumLimit)))
        ?? CheckWhole(MaxActiveDownloads, 0, MaximumActive,
            _("Maximum active downloads must be a whole number from {0} to {1}.", Whole(0), Whole(MaximumActive)))
        ?? CheckWhole(MaxActiveSeeds, 0, MaximumActive,
            _("Maximum active seeds must be a whole number from {0} to {1}.", Whole(0), Whole(MaximumActive)))
        ?? (GoalKind == SeedingGoalKind.Ratio
            ? CheckNumber(Ratio, MinimumRatio, MaximumRatio,
                _("The ratio must be a number from {0} to {1}.", Number(MinimumRatio), Number(MaximumRatio)))
            : null)
        ?? (GoalKind == SeedingGoalKind.SeedingTime
            ? CheckNumber(Hours, MinimumHours, MaximumHours,
                _("The hours must be a number from {0} to {1}.", Number(MinimumHours), Number(MaximumHours)))
            : null);

    /// <summary>
    /// <paramref name="settings"/> with the page's values; call it once <see cref="Check"/> found nothing wrong. A
    /// ratio or a number of hours for a goal that isn't chosen is kept only when it's in range.
    /// </summary>
    public ConnectionSettings WriteTo(ConnectionSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);
        var goal = settings.SeedingGoal ?? new SeedingGoalSettings();

        return settings with {
            Port = ReadWhole(Port) ?? settings.Port,
            MaxConnections = ReadWhole(MaxConnections) ?? settings.MaxConnections,
            DownloadLimitKBps = ReadWhole(DownloadLimit) ?? settings.DownloadLimitKBps,
            UploadLimitKBps = ReadWhole(UploadLimit) ?? settings.UploadLimitKBps,
            MaxActiveDownloads = ReadWhole(MaxActiveDownloads) ?? settings.MaxActiveDownloads,
            MaxActiveSeeds = ReadWhole(MaxActiveSeeds) ?? settings.MaxActiveSeeds,
            PauseOnMetered = PauseOnMetered.IsChecked,
            SeedingGoal = goal with {
                Kind = GoalKind,
                Ratio = ReadNumber(Ratio) is { } ratio && ratio is >= MinimumRatio and <= MaximumRatio
                    ? ratio
                    : goal.Ratio,
                Hours = ReadNumber(Hours) is { } hours && hours is >= MinimumHours and <= MaximumHours
                    ? hours
                    : goal.Hours,
            },
        };
    }

    /// <summary>
    /// A whole number as the user typed it, in the interface language's format, group separators allowed; null when
    /// it isn't one.
    /// </summary>
    internal static int? ParseWhole(string text) =>
        Int32.TryParse(text.Trim(), NumberStyles.Integer | NumberStyles.AllowThousands, CultureInfo.CurrentCulture,
            out var value)
            ? value
            : null;

    /// <summary>
    /// A number as the user typed it, in the interface language's format or with a point; null when it isn't one.
    /// </summary>
    internal static double? ParseNumber(string text) {
        var trimmed = text.Trim();
        const NumberStyles Styles = NumberStyles.Float | NumberStyles.AllowThousands;
        if (Double.TryParse(trimmed, Styles, CultureInfo.CurrentCulture, out var value)
            || Double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) {
            return Double.IsFinite(value) ? value : null;
        }

        return null;
    }

    /// <summary>A whole number written for the user, without group separators: "65535".</summary>
    internal static string Whole(int value) => value.ToString(CultureInfo.CurrentCulture);

    /// <summary>A number written for the user, in the interface language's format: "0.1", or "0,1" in French.</summary>
    internal static string Number(double value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    private static int? ReadWhole(TextCtrl field) => ParseWhole(field.Value);

    private static double? ReadNumber(TextCtrl field) => ParseNumber(field.Value);

    private static FieldError? CheckWhole(TextCtrl field, int minimum, int maximum, string message) =>
        ReadWhole(field) is { } value && value >= minimum && value <= maximum ? null : new FieldError(field, message);

    private static FieldError? CheckNumber(TextCtrl field, double minimum, double maximum, string message) =>
        ReadNumber(field) is { } value && value >= minimum && value <= maximum ? null : new FieldError(field, message);

    /// <summary>Only the field of the goal chosen can be changed.</summary>
    private void EnableGoalFields() {
        Ratio.IsEnabled = GoalKind == SeedingGoalKind.Ratio;
        Hours.IsEnabled = GoalKind == SeedingGoalKind.SeedingTime;
    }
}
