using Oire.Ondine.Utils;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// A field, read-only to typing, that records the key combination pressed in it, and shows it in words
/// ("Ctrl+Alt+Shift+O"), which screen readers read. Backspace clears it, meaning no key. A combination needs Ctrl or
/// Alt: a key pressed without either is refused, and the field says so.
/// </summary>
/// <remarks>
/// The keys arrive through <see cref="Window.CharHook"/>, which wxWidgets sends to the focused window before the
/// dialog's navigation and mnemonics see them, so Alt+letter is recorded rather than jumping to a field. Tab,
/// Escape, Enter, the arrows and the like, alone, go on as usual, so the user can leave the field and close the
/// dialog; so does Alt+F4. CharHook comes only from real typing, so tests call <see cref="HandleKey"/>.
/// </remarks>
internal sealed class HotkeyField: TextCtrl {
    private readonly IAnnouncer _announcer;

    /// <param name="parent">The page it's on.</param>
    /// <param name="hotkey">The combination it starts with; null for none.</param>
    /// <param name="announcer">Says what the field recorded, or why it didn't.</param>
    public HotkeyField(Window parent, Hotkey? hotkey, IAnnouncer announcer)
        : base(parent, TextFor(hotkey), style: TextCtrlStyle.ReadOnly) {
        _announcer = announcer ?? throw new ArgumentNullException(nameof(announcer));
        Hotkey = hotkey;

        // wxWidgets leaves a read-only single-line field out of the Tab order on Windows.
        EnableFocusFromKeyboard();
        CharHook += (_, e) => {
            if (!HandleKey(e.KeyCode, e.Modifiers)) {
                e.Skip();
            }
        };
    }

    /// <summary>The combination recorded, or null for none.</summary>
    public Hotkey? Hotkey { get; private set; }

    /// <summary>The combination as the settings write it: "Ctrl+Alt+Shift+O", or empty for none.</summary>
    public string Setting => Hotkey?.ToString() ?? String.Empty;

    /// <summary>What the field shows for <paramref name="hotkey"/>: its words, or "None".</summary>
    public static string TextFor(Hotkey? hotkey) => hotkey?.ToString() ?? _("None");

    /// <summary>
    /// A key pressed in the field: records a combination with Ctrl or Alt, clears the field on Backspace, refuses a
    /// key that would need Ctrl or Alt, and lets every other key go on.
    /// </summary>
    /// <returns>True when the field took the key, false when it goes on to wxWidgets.</returns>
    internal bool HandleKey(KeyCode key, KeyModifiers modifiers) {
        var held = ModifiersOf(modifiers);
        var needed = HotkeyModifiers.Ctrl | HotkeyModifiers.Alt;

        if (key == KeyCode.Back && held == HotkeyModifiers.None) {
            Set(null);
            return true;
        }

        if (VirtualKeyOf(key) is not { } virtualKey) {
            return false;
        }

        if ((held & needed) == HotkeyModifiers.None) {
            // The arrows, Home, End and the page keys move through the field; only keys a combination could end
            // in are refused.
            if (IsMovementKey(key)) {
                return false;
            }

            _announcer.Announce(_("Press the key together with Ctrl or Alt."), AnnouncementPriority.Medium);
            return true;
        }

        // Alt+F4 still closes the dialog.
        if (key == KeyCode.F4 && held == HotkeyModifiers.Alt) {
            return false;
        }

        Set(new Hotkey(held, virtualKey));
        return true;
    }

    /// <summary>
    /// The Windows virtual-key code of a key a combination can end in (a letter, a digit, F1 to F24, Space, Insert,
    /// Delete, the arrows, Home, End and the page keys), or null for any other key.
    /// </summary>
    internal static int? VirtualKeyOf(KeyCode key) => key switch {
        >= (KeyCode)'A' and <= (KeyCode)'Z' or >= (KeyCode)'0' and <= (KeyCode)'9' => (int)key,
        >= KeyCode.F1 and <= KeyCode.F24 => 0x70 + (key - KeyCode.F1),
        KeyCode.Space => 0x20,
        KeyCode.PageUp => 0x21,
        KeyCode.PageDown => 0x22,
        KeyCode.End => 0x23,
        KeyCode.Home => 0x24,
        KeyCode.Left => 0x25,
        KeyCode.Up => 0x26,
        KeyCode.Right => 0x27,
        KeyCode.Down => 0x28,
        KeyCode.Insert => 0x2D,
        KeyCode.Delete => 0x2E,
        _ => null,
    };

    private static bool IsMovementKey(KeyCode key) => key is KeyCode.Left or KeyCode.Right or KeyCode.Up
        or KeyCode.Down or KeyCode.Home or KeyCode.End or KeyCode.PageUp or KeyCode.PageDown or KeyCode.Insert;

    private static HotkeyModifiers ModifiersOf(KeyModifiers modifiers) {
        var held = HotkeyModifiers.None;
        if (modifiers.HasFlag(KeyModifiers.Control)) {
            held |= HotkeyModifiers.Ctrl;
        }

        if (modifiers.HasFlag(KeyModifiers.Alt)) {
            held |= HotkeyModifiers.Alt;
        }

        if (modifiers.HasFlag(KeyModifiers.Shift)) {
            held |= HotkeyModifiers.Shift;
        }

        if (modifiers.HasFlag(KeyModifiers.Meta)) {
            held |= HotkeyModifiers.Win;
        }

        return held;
    }

    private void Set(Hotkey? hotkey) {
        Hotkey = hotkey;
        var text = TextFor(hotkey);
        ChangeValue(text);
        _announcer.Announce(text, AnnouncementPriority.Medium);
    }
}
