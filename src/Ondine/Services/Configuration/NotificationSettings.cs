namespace Oire.Ondine.Services.Configuration;

/// <summary>The Notifications page of Settings: which background events notify, and how.</summary>
internal sealed record NotificationSettings {
    public bool Finished { get; set; } = true;

    public bool VpnLost { get; set; } = true;

    public bool VpnBack { get; set; } = true;

    public bool Errors { get; set; } = true;

    /// <summary>Pausing for a metered network, and resuming when it isn't any more.</summary>
    public bool Metered { get; set; } = true;

    /// <summary>Whether Windows toasts are shown.</summary>
    public bool Toasts { get; set; } = true;

    /// <summary>Whether Ondine's own sounds play.</summary>
    public bool Sounds { get; set; } = true;
}
