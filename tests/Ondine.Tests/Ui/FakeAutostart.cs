using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>An <see cref="IAutostart"/> that records what it's asked, and refuses when a test says Windows would.</summary>
internal sealed class FakeAutostart: IAutostart {
    public bool IsEnabled { get; private set; }

    /// <summary>Whether Windows refuses the change.</summary>
    public bool Refuses { get; set; }

    /// <summary>Every value asked for, in order.</summary>
    public List<bool> Requests { get; } = [];

    public bool Apply(bool enabled) {
        Requests.Add(enabled);
        if (Refuses) {
            return false;
        }

        IsEnabled = enabled;
        return true;
    }
}
