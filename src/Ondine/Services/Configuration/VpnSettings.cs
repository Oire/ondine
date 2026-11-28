namespace Oire.Ondine.Services.Configuration;

/// <summary>The VPN protection page of Settings: the kill switch.</summary>
internal sealed record VpnSettings {
    /// <summary>Whether the kill switch is on. Off by default; the first-run prompt offers it.</summary>
    public bool Enabled { get; set; }

    /// <summary>The chosen adapter's name, matched first.</summary>
    public string? AdapterName { get; set; }

    /// <summary>The chosen adapter's Id, matched when no adapter has the name.</summary>
    public string? AdapterId { get; set; }

    /// <summary>Whether torrents stopped by a block resume by themselves when the VPN is back.</summary>
    public bool AutoResume { get; set; }

    /// <summary>Whether the first-run prompt about the kill switch has been answered.</summary>
    public bool FirstRunPromptShown { get; set; }
}
