using Oire.Ondine.Utils;

namespace Oire.Ondine.Services;

/// <summary>
/// Owns Ondine's global show/hide key: registers it with Windows and says when it's pressed. What the window side
/// uses, and what tests fake.
/// </summary>
internal interface IHotkeyRegistrar: IDisposable {
    /// <summary>Raised on the GUI thread when the key is pressed, wherever the focus is.</summary>
    event EventHandler? Pressed;

    /// <summary>The key registered now, or null for none.</summary>
    Hotkey? Current { get; }

    /// <summary>
    /// Replaces the registered key with <paramref name="hotkey"/>; null registers none. The old key is freed
    /// first, so it's gone even when the new one can't be had.
    /// </summary>
    /// <returns>False when Windows refused the key, usually because another program has it.</returns>
    bool Register(Hotkey? hotkey);
}
