namespace Oire.Ondine.KillSwitch;

/// <summary>
/// Puts new kill switch settings in force: what the Settings dialog changes when the user turns VPN protection on
/// or off or picks another adapter, and what tests fake.
/// </summary>
internal interface IKillSwitchControl {
    /// <summary>
    /// Puts <paramref name="options"/> in force and checks the adapter at once: turning the switch on, or choosing
    /// another adapter, stops the engine first and starts it again only on that adapter's address.
    /// </summary>
    Task ConfigureAsync(KillSwitchOptions options);
}
