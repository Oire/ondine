using WxKit;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// What the Settings pages share in their layout: a field with its label just before it, a note, which the controls
/// it explains get as their accessible description, and the page's border. Sizes come from the text and from
/// <see cref="Window.FromDip(Int32)"/>, so they scale with the DPI.
/// </summary>
internal static class PageLayout {
    /// <summary>How many average characters wide a note is before it wraps.</summary>
    private const int NoteCharacters = 64;

    /// <summary>The space between the rows and around the page, in device-independent pixels.</summary>
    public static int Gap(Window window) => window.FromDip(8);

    /// <summary>
    /// A label, then a text field made just after it, so a screen reader names the field after the label; both go in
    /// the form's two columns.
    /// </summary>
    /// <param name="width">How many average characters the field shows without scrolling.</param>
    public static TextCtrl AddTextField(Window page, FlexGridSizer form, string label, string value, int width) {
        AddLabel(page, form, label);
        var field = new TextCtrl(page, value);
        field.MinSize = new Size(page.GetTextExtent(new string('0', width)).Width + page.FromDip(16), -1);
        form.Add(field, SizerFlags.Default.Expand().CenterVertical());
        return field;
    }

    /// <summary>A label, then a choice made just after it, in the form's two columns.</summary>
    public static Choice AddChoice(Window page, FlexGridSizer form, string label, IEnumerable<string> choices) {
        AddLabel(page, form, label);
        var choice = new Choice(page, choices);
        form.Add(choice, SizerFlags.Default.Expand().CenterVertical());
        return choice;
    }

    /// <summary>A label in the form's first column.</summary>
    public static StaticText AddLabel(Window page, FlexGridSizer form, string label) {
        var text = new StaticText(page, label);
        form.Add(text, SizerFlags.Default.CenterVertical());
        return text;
    }

    /// <summary>A two-column form: labels in the first column, fields in the second, which grows.</summary>
    public static FlexGridSizer Form(Window page) {
        var gap = Gap(page);
        var form = new FlexGridSizer(2, new Size(gap, gap));
        form.AddGrowableColumn(1, 1);
        return form;
    }

    /// <summary>A note that explains the fields around it, wrapped to a readable width.</summary>
    public static StaticText Note(Window page, string text) {
        var note = new StaticText(page, text);
        note.Wrap(page.GetTextExtent(new string('x', NoteCharacters)).Width);
        return note;
    }

    /// <summary>
    /// A note that explains <paramref name="controls"/>, wrapped as <see cref="Note"/> wraps it, and given to each of
    /// them as its accessible description, so a screen reader speaks it when the focus reaches the control.
    /// </summary>
    public static StaticText Note(Window page, string text, params Window[] controls) {
        foreach (var control in controls) {
            control.Accessible = new DescriptionProvider(text, keyEntry: control is HotkeyField);
        }

        return Note(page, text);
    }

    /// <summary>A check box.</summary>
    public static CheckBox CheckBox(Window page, string label, bool isChecked) =>
        new(page, label) { IsChecked = isChecked };

    /// <summary>Adds <paramref name="item"/> to the page's column, with the gap above it.</summary>
    public static void Add(BoxSizer column, Window item, bool expand = false) {
        var flags = SizerFlags.Default.Border(Direction.Top, Gap(item));
        column.Add(item, expand ? flags.Expand() : flags);
    }

    /// <summary>Adds <paramref name="sizer"/> to the page's column, with the gap above it.</summary>
    public static void Add(BoxSizer column, Window page, Sizer sizer) =>
        column.Add(sizer, SizerFlags.Default.Expand().Border(Direction.Top, Gap(page)));

    /// <summary>Puts <paramref name="column"/> on <paramref name="page"/> with the page's border around it.</summary>
    public static void Finish(Window page, BoxSizer column) {
        var border = new BoxSizer(Orientation.Vertical);
        border.Add(column, new SizerFlags(1).Expand().Border(Direction.Left | Direction.Right | Direction.Bottom,
            Gap(page)));
        page.Sizer = border;
    }
}
