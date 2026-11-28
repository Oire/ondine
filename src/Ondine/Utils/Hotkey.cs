using System.Globalization;

namespace Oire.Ondine.Utils;

/// <summary>
/// A global key combination, such as Ctrl+Alt+Shift+O: its modifiers and its key's Windows virtual-key code. It's
/// written in settings, and shown, as the modifiers in the order Ctrl, Alt, Shift, Win, then the key, joined by
/// "+". A combination needs Ctrl or Alt, so it can't take an ordinary key away from other programs.
/// </summary>
/// <param name="Modifiers">The modifier keys.</param>
/// <param name="VirtualKey">The key's virtual-key code.</param>
internal sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey) {
    private const char Separator = '+';

    /// <summary>The keys a combination can end in, other than letters, digits and F1 to F24.</summary>
    private static readonly Dictionary<string, int> NamedKeys = new(StringComparer.OrdinalIgnoreCase) {
        ["Space"] = 0x20,
        ["PageUp"] = 0x21,
        ["PageDown"] = 0x22,
        ["End"] = 0x23,
        ["Home"] = 0x24,
        ["Left"] = 0x25,
        ["Up"] = 0x26,
        ["Right"] = 0x27,
        ["Down"] = 0x28,
        ["Insert"] = 0x2D,
        ["Delete"] = 0x2E,
    };

    private static readonly Dictionary<string, HotkeyModifiers> ModifierNames = new(StringComparer.OrdinalIgnoreCase) {
        ["Ctrl"] = HotkeyModifiers.Ctrl,
        ["Control"] = HotkeyModifiers.Ctrl,
        ["Alt"] = HotkeyModifiers.Alt,
        ["Shift"] = HotkeyModifiers.Shift,
        ["Win"] = HotkeyModifiers.Win,
        ["Windows"] = HotkeyModifiers.Win,
    };

    /// <summary>
    /// Reads <paramref name="text"/>, such as "Ctrl+Alt+Shift+O", ignoring case and spaces. Empty text is no
    /// hotkey: true, with <paramref name="hotkey"/> null.
    /// </summary>
    /// <returns>False when the text isn't a combination Ondine can register.</returns>
    public static bool TryParse(string? text, out Hotkey? hotkey) {
        hotkey = null;
        if (String.IsNullOrWhiteSpace(text)) {
            return true;
        }

        var parts = text.Split(Separator, StringSplitOptions.TrimEntries);
        if (parts.Any(static part => part.Length == 0)) {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        foreach (var part in parts[..^1]) {
            if (!ModifierNames.TryGetValue(part, out var modifier) || modifiers.HasFlag(modifier)) {
                return false;
            }

            modifiers |= modifier;
        }

        if (!TryReadKey(parts[^1], out var key)
            || (modifiers & (HotkeyModifiers.Ctrl | HotkeyModifiers.Alt)) == HotkeyModifiers.None) {
            return false;
        }

        hotkey = new Hotkey(modifiers, key);
        return true;
    }

    /// <summary>
    /// Reads <paramref name="text"/> as <see cref="TryParse"/> does: null for empty text.
    /// </summary>
    /// <exception cref="FormatException">The text isn't a combination Ondine can register.</exception>
    public static Hotkey? Parse(string? text) => TryParse(text, out var hotkey)
        ? hotkey
        : throw new FormatException($"\"{text}\" isn't a key combination with Ctrl or Alt and one key.");

    /// <summary>"Ctrl+Alt+Shift+O".</summary>
    public override string ToString() {
        List<string> parts = [];
        if (Modifiers.HasFlag(HotkeyModifiers.Ctrl)) {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Win)) {
            parts.Add("Win");
        }

        parts.Add(KeyName(VirtualKey));
        return String.Join(Separator, parts);
    }

    /// <summary>The name a key is written with: "O", "5", "F12", "PageUp".</summary>
    private static string KeyName(int key) => key switch {
        >= 'A' and <= 'Z' or >= '0' and <= '9' => ((char)key).ToString(),
        >= 0x70 and <= 0x87 => "F" + (key - 0x70 + 1).ToString(CultureInfo.InvariantCulture),
        _ => NamedKeys.FirstOrDefault(pair => pair.Value == key).Key
            ?? "0x" + key.ToString("X2", CultureInfo.InvariantCulture),
    };

    private static bool TryReadKey(string name, out int key) {
        key = 0;
        if (name.Length == 1 && Char.IsAsciiLetterOrDigit(name[0])) {
            key = Char.ToUpperInvariant(name[0]);
            return true;
        }

        if (name.Length > 1 && (name[0] is 'F' or 'f')
            && Int32.TryParse(name.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            && number is >= 1 and <= 24) {
            key = 0x70 + number - 1;
            return true;
        }

        return NamedKeys.TryGetValue(name, out key);
    }
}
