namespace Oire.Ondine.Utils;

/// <summary>The modifier keys of a <see cref="Hotkey"/>, with the values Windows' <c>RegisterHotKey</c> takes.</summary>
[Flags]
internal enum HotkeyModifiers {
    None = 0,
    Alt = 0x0001,
    Ctrl = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,
}
