using WxKit;

namespace Oire.Ondine.Ui;

/// <summary>
/// Gives a control the text of the note beside it as its accessible description, which screen readers speak after
/// its name and value when the focus reaches it: the visible note is a separate static text that a user tabbing
/// through never hears. Everything else, the name from the label before the control included, comes from the
/// control's standard accessible object.
/// </summary>
/// <remarks>
/// A field that records a key combination is read-only to typing, but not to the user: <c>keyEntry</c> leaves the
/// read-only state out, so it isn't announced as a field that can't be changed.
/// </remarks>
internal sealed class DescriptionProvider: Accessible {
    private readonly string _description;
    private readonly bool _keyEntry;

    /// <param name="window">The control described; it keeps this object as long as it exists.</param>
    /// <param name="description">The note's text.</param>
    /// <param name="keyEntry">Whether the control records the keys pressed in it, and so isn't read-only.</param>
    public DescriptionProvider(Window window, string description, bool keyEntry = false) : base(window) {
        _description = description ?? throw new ArgumentNullException(nameof(description));
        _keyEntry = keyEntry;
    }

    /// <summary>What a screen reader is given as the description of the control itself, for tests.</summary>
    internal string? Description => GetDescription(0);

    /// <summary>
    /// What a screen reader is given as the control's state, or null for the standard one; for tests.
    /// </summary>
    internal AccessibleStates? State => GetState(0);

    protected override string? GetDescription(int childId) => childId == 0 ? _description : null;

    protected override AccessibleStates? GetState(int childId) {
        if (!_keyEntry || childId != 0) {
            return null;
        }

        return AccessibleStates.Focusable | (Window.HasFocus ? AccessibleStates.Focused : AccessibleStates.None);
    }
}
