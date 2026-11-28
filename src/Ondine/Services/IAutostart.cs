namespace Oire.Ondine.Services;

/// <summary>Whether Ondine starts with Windows; what the Settings dialog changes, and what tests fake.</summary>
internal interface IAutostart {
    /// <summary>Whether Windows starts Ondine when the user signs in: the Run entry exists.</summary>
    bool IsEnabled { get; }

    /// <summary>Writes or removes the Run entry to match <paramref name="enabled"/>.</summary>
    /// <returns>False when Windows refused the change, which is logged.</returns>
    bool Apply(bool enabled);
}
