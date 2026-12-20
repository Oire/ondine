using System.Reflection;
using static WxKit.Gettext;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>What Help, then About shows, in plain logic; the main window hands it to <c>AboutBox.Show</c>.</summary>
internal sealed record AboutInfo {
    /// <summary>The copyright line, which isn't translated.</summary>
    public const string CopyrightLine = "Copyright © Oire Software";

    /// <summary>Ondine's website.</summary>
    public const string WebSiteAddress = "https://ondine.oire.dev";

    public required string Name { get; init; }

    /// <summary>The version, from the assembly's informational version.</summary>
    public required string Version { get; init; }

    public required string Description { get; init; }

    public required string Copyright { get; init; }

    /// <summary>The license line.</summary>
    public required string License { get; init; }

    /// <summary>The line that says who answers for what Ondine downloads and shares: its user.</summary>
    public required string Responsibility { get; init; }

    public required string WebSite { get; init; }

    /// <summary>The About box's contents for <paramref name="assembly"/>, Ondine's own.</summary>
    public static AboutInfo For(Assembly assembly) {
        ArgumentNullException.ThrowIfNull(assembly);

        return new AboutInfo {
            Name = App.Name,
            Version = VersionOf(assembly),
            Description = _("An accessible BitTorrent client with a VPN kill switch."),
            Copyright = CopyrightLine,
            License = _("Licensed under the Apache License, Version 2.0."),
            Responsibility = _("You are responsible for what you download and share with Ondine."),
            WebSite = WebSiteAddress,
        };
    }

    /// <summary>
    /// The informational version GitVersion writes, without build metadata after a "+", or the assembly version
    /// when there's none.
    /// </summary>
    public static string VersionOf(Assembly assembly) {
        ArgumentNullException.ThrowIfNull(assembly);
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (String.IsNullOrWhiteSpace(informational)) {
            return assembly.GetName().Version?.ToString() ?? String.Empty;
        }

        var metadata = informational.IndexOf('+', StringComparison.Ordinal);
        return metadata >= 0 ? informational[..metadata] : informational;
    }
}
