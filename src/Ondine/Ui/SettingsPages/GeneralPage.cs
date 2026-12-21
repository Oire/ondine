using Oire.Ondine.Services.Configuration;
using Oire.Ondine.Utils;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui.SettingsPages;

/// <summary>
/// The General page of Settings: the interface language, starting with Windows, close to tray, asking before
/// adding, reserving disk space, checking for updates, the default download folder, and the global show/hide key.
/// The list's columns aren't here: they're in View, then Columns.
/// </summary>
internal sealed class GeneralPage: Panel {
    /// <summary>The language codes in the order the choice lists them: the system's language first.</summary>
    private readonly List<string> _languages = [GeneralSettings.SystemLanguage, .. LanguageList.SupportedCodes];

    /// <param name="parent">The dialog's notebook.</param>
    /// <param name="settings">The General settings to show.</param>
    /// <param name="announcer">The dialog's announcer, for the hotkey field.</param>
    public GeneralPage(Window parent, GeneralSettings settings, IAnnouncer announcer) : base(parent) {
        ArgumentNullException.ThrowIfNull(settings);
        var column = new BoxSizer(Orientation.Vertical);

        var languageForm = PageLayout.Form(this);
        // TRANSLATORS: The first interface language in Settings: whichever language Windows is in.
        string[] names = [_("System"), .. LanguageList.SupportedCodes.Select(LanguageList.NativeName)];
        Language = PageLayout.AddChoice(this, languageForm, _("Interface &language:"), names);
        var resolved = LanguageList.Resolve(settings.Language);
        Language.SelectedIndex = resolved is null ? 0 : _languages.IndexOf(resolved);
        PageLayout.Add(column, this, languageForm);

        StartWithWindows = PageLayout.CheckBox(this, _("&Start Ondine when I sign in to Windows"),
            settings.StartWithWindows);
        PageLayout.Add(column, StartWithWindows);
        CloseToTray = PageLayout.CheckBox(this, _("&Close to the system tray"), settings.CloseToTray);
        PageLayout.Add(column, CloseToTray);
        AskBeforeAdding = PageLayout.CheckBox(this, _("Ask &where to save and which files to download"),
            settings.AskBeforeAdding);
        PageLayout.Add(column, AskBeforeAdding);
        ReserveDiskSpace = PageLayout.CheckBox(this, _("&Reserve disk space when adding"), settings.ReserveDiskSpace);
        PageLayout.Add(column, ReserveDiskSpace);
        CheckForUpdates = PageLayout.CheckBox(this, _("Check for &updates on startup"),
            settings.CheckForUpdatesOnStartup);
        PageLayout.Add(column, CheckForUpdates);

        var folderForm = PageLayout.Form(this);
        PageLayout.AddLabel(this, folderForm, _("Default download &folder:"));
        DownloadFolder = new TextCtrl(this, settings.DownloadFolder);
        DownloadFolder.MinSize = new Size(GetTextExtent(new string('x', 40)).Width, -1);
        BrowseButton = new Button(this, _("&Browse..."));
        BrowseButton.Click += (_, _) => Browse();
        var folderRow = new BoxSizer(Orientation.Horizontal);
        folderRow.Add(DownloadFolder, new SizerFlags(1).CenterVertical().Border(Direction.Right, PageLayout.Gap(this)));
        folderRow.Add(BrowseButton, SizerFlags.Default.CenterVertical());
        folderForm.Add(folderRow, SizerFlags.Default.Expand());

        // A setting that isn't a key shows as none, as it registers none.
        var hotkey = Hotkey.TryParse(settings.ShowHideHotkey, out var parsed) ? parsed : null;
        PageLayout.AddLabel(this, folderForm, _("Show or hide Ondine from an&ywhere:"));
        HotkeyField = new HotkeyField(this, hotkey, announcer);
        folderForm.Add(HotkeyField, SizerFlags.Default.Expand().CenterVertical());
        PageLayout.Add(column, this, folderForm);
        PageLayout.Add(column, PageLayout.Note(this,
            _("To change the key, press the new one in the field, with Ctrl or Alt. Backspace turns it off."),
            HotkeyField));

        PageLayout.Finish(this, column);
    }

    internal Choice Language { get; }

    internal CheckBox StartWithWindows { get; }

    internal CheckBox CloseToTray { get; }

    internal CheckBox AskBeforeAdding { get; }

    internal CheckBox ReserveDiskSpace { get; }

    internal CheckBox CheckForUpdates { get; }

    internal TextCtrl DownloadFolder { get; }

    internal Button BrowseButton { get; }

    internal HotkeyField HotkeyField { get; }

    /// <summary>Shows the folder picker and returns the id of the button that closed it; tests replace it.</summary>
    internal Func<Dialog, int> ShowModalDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>The language chosen, as the settings write it: <c>System</c> or a code such as <c>fr</c>.</summary>
    public string LanguageSetting => _languages[Math.Clamp(Language.SelectedIndex, 0, _languages.Count - 1)];

    /// <summary>What's wrong with the page, or null when it can be saved.</summary>
    public FieldError? Check() => DownloadFolder.Value.Trim().Length == 0
        ? new FieldError(DownloadFolder, _("Choose the default download folder."))
        : null;

    /// <summary><paramref name="settings"/> with the page's values.</summary>
    public GeneralSettings WriteTo(GeneralSettings settings) {
        ArgumentNullException.ThrowIfNull(settings);
        return settings with {
            Language = LanguageSetting,
            StartWithWindows = StartWithWindows.IsChecked,
            CloseToTray = CloseToTray.IsChecked,
            AskBeforeAdding = AskBeforeAdding.IsChecked,
            ReserveDiskSpace = ReserveDiskSpace.IsChecked,
            CheckForUpdatesOnStartup = CheckForUpdates.IsChecked,
            DownloadFolder = DownloadFolder.Value.Trim(),
            ShowHideHotkey = HotkeyField.Setting,
        };
    }

    /// <summary>Browse: picks the default download folder, starting from the one in the field.</summary>
    internal void Browse() {
        using var picker = new DirDialog(this, _("Choose the default download folder"), DownloadFolder.Value.Trim());
        if (ShowModalDialog(picker) == StandardId.Ok && !String.IsNullOrWhiteSpace(picker.Path)) {
            DownloadFolder.Value = picker.Path;
        }

        DownloadFolder.SetFocus();
    }
}
