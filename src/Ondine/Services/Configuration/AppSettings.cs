namespace Oire.Ondine.Services.Configuration;

/// <summary>
/// Everything <c>settings.json</c> holds, one record per section. Missing properties take these defaults, so
/// later versions can add settings; <see cref="SettingsService"/> also puts back a section or value that's null
/// or out of range.
/// </summary>
/// <remarks>
/// The properties have setters rather than <c>init</c> on purpose: System.Text.Json's source generator sets
/// every <c>init</c> property when it creates a record, so a property missing from the file would get
/// <c>false</c> or null instead of the default written here. Treat a loaded instance as read-only all the same:
/// make changes with <c>with</c> and hand them to <see cref="SettingsService.Update"/>.
/// </remarks>
internal sealed record AppSettings {
    public GeneralSettings General { get; set; } = new();

    public ConnectionSettings Connection { get; set; } = new();

    public VpnSettings Vpn { get; set; } = new();

    public NotificationSettings Notifications { get; set; } = new();

    public ViewSettings View { get; set; } = new();
}
