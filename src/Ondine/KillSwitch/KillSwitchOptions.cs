namespace Oire.Ondine.KillSwitch;

/// <summary>The kill switch's own options, mapped from the VPN protection page of Settings by <c>SettingsMapper</c>.</summary>
internal sealed record KillSwitchOptions {
    /// <summary>The kill switch is off.</summary>
    public static KillSwitchOptions Off { get; } = new();

    /// <summary>Whether the kill switch is on.</summary>
    public bool Enabled { get; init; }

    /// <summary>The chosen adapter's name, matched first.</summary>
    public string? AdapterName { get; init; }

    /// <summary>The chosen adapter's Id, matched when no adapter has the name.</summary>
    public string? AdapterId { get; init; }

    /// <summary>Whether the torrents a block stopped resume by themselves when the VPN is back.</summary>
    public bool AutoResume { get; init; }
}
