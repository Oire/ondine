using Oire.Ondine.Services;
using Oire.Ondine.Utils;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// An <see cref="IHotkeyRegistrar"/> that registers nothing with Windows: it records the keys asked for, refuses
/// the ones a test says are taken, and raises <see cref="Pressed"/> when told.
/// </summary>
internal sealed class FakeHotkeyRegistrar: IHotkeyRegistrar {
    public event EventHandler? Pressed;

    public Hotkey? Current { get; private set; }

    /// <summary>The keys another program has.</summary>
    public HashSet<Hotkey> Taken { get; } = [];

    /// <summary>Every key asked for, null for none, in order.</summary>
    public List<Hotkey?> Requests { get; } = [];

    public bool IsDisposed { get; private set; }

    public bool Register(Hotkey? hotkey) {
        Requests.Add(hotkey);
        Current = hotkey is not null && Taken.Contains(hotkey) ? null : hotkey;
        return hotkey is null || Current is not null;
    }

    public void Press() => Pressed?.Invoke(this, EventArgs.Empty);

    public void Dispose() => IsDisposed = true;
}
