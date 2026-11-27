using Oire.Ondine.Engine;
using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// Asks where to save one torrent and, for a torrent file, which of its files to download; shown for each torrent
/// in turn when "Ask where to save and which files" is on. A magnet link shows only the folder, since its files
/// aren't known until its details arrive. Cancel, or Escape, skips this torrent only.
/// </summary>
internal sealed class AddTorrentDialog: Dialog {
    /// <summary>How many files the list shows without scrolling, at most.</summary>
    private const int VisibleFileRows = 10;

    private readonly AddPrompt _prompt;

    /// <param name="parent">The main window.</param>
    /// <param name="prompt">The torrent, its files, its position among those added together, and the folder.</param>
    public AddTorrentDialog(Window parent, AddPrompt prompt)
        : base(parent, TitleFor(prompt), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _prompt = prompt ?? throw new ArgumentNullException(nameof(prompt));

        // Made first, so it isn't the label before any control.
        Announcer = new Announcer(new LiveRegion(this));

        var gap = FromDip(8);
        var sides = Direction.Left | Direction.Right;
        var sizer = new BoxSizer(Orientation.Vertical);

        var folderLabel = new StaticText(this, _("&Save in:"));
        FolderField = new TextCtrl(this, prompt.Folder);
        BrowseButton = new Button(this, _("&Browse..."));
        BrowseButton.Click += (_, _) => Browse();

        // Wide enough for the folder offered, or for a usual path when it's short.
        var fieldWidth = Math.Max(GetTextExtent(prompt.Folder).Width, GetTextExtent(new string('x', 40)).Width);
        FolderField.MinSize = new Size(fieldWidth + FromDip(16), -1);

        var folderRow = new BoxSizer(Orientation.Horizontal);
        folderRow.Add(FolderField, new SizerFlags(1).CenterVertical().Border(Direction.Right, gap));
        folderRow.Add(BrowseButton, SizerFlags.Default.CenterVertical());

        sizer.Add(folderLabel, SizerFlags.Default.Border(sides | Direction.Top, gap));
        sizer.Add(folderRow, SizerFlags.Default.Expand().Border(Direction.All, gap));

        if (prompt.Files is { } files) {
            var filesLabel = new StaticText(this, _("&Files to download:"));
            FileList = new ListView(this, style: ListCtrlStyle.Report);

            // Screen readers don't take a list's name from the label before it.
            FileList.SetAccessibleName(_("Files to download"));
            FileList.EnableCheckBoxes();
            FileList.AppendColumn(_("File"), width: Columns.FitHeading);
            FileList.AppendColumn(_("Size"), ListColumnFormat.Right, Columns.FitHeading);

            for (var row = 0; row < files.Count; row++) {
                FileList.InsertItem(row, files[row].Path);
                FileList.SetItem(row, 1, Formatting.Size(files[row].Size));
                FileList.CheckItem(row, true);
            }

            FitListToRows(files);
            sizer.Add(filesLabel, SizerFlags.Default.Border(sides, gap));
            sizer.Add(FileList, new SizerFlags(1).Expand().Border(Direction.All, gap));
        }

        var buttons = new StdDialogButtonSizer();
        var ok = new Button(this, id: StandardId.Ok);
        ok.Click += (_, _) => {
            if (TryAccept()) {
                EndModal(StandardId.Ok);
            }
        };
        buttons.AddButton(ok);
        buttons.AddButton(new Button(this, id: StandardId.Cancel));
        buttons.Realize();
        ok.SetDefault();
        sizer.Add(buttons, SizerFlags.Default.Expand().Border(sides | Direction.Bottom, gap));

        Sizer = sizer;
        Fit();
        CenterOnParent();

        if (FileList is { ItemCount: > 0 }) {
            FileList.Focus(0);
        }

        FolderField.SetFocus();
    }

    /// <summary>The folder field.</summary>
    internal TextCtrl FolderField { get; }

    /// <summary>The Browse button, which picks the folder.</summary>
    internal Button BrowseButton { get; }

    /// <summary>The checkable list of a torrent file's files; null for a magnet link.</summary>
    internal ListView? FileList { get; }

    /// <summary>What the dialog tells screen readers when OK can't go ahead.</summary>
    internal Announcer Announcer { get; }

    /// <summary>Shows the folder picker and returns the id of the button that closed it; tests replace it.</summary>
    internal Func<Dialog, int> ShowModalDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>The folder to save in, as typed or picked.</summary>
    public string Folder => FolderField.Value.Trim();

    /// <summary>The indexes of the files left unchecked, or null when every file is to be downloaded.</summary>
    public IReadOnlySet<int>? SkippedFiles {
        get {
            if (FileList is null || _prompt.Files is not { } files) {
                return null;
            }

            HashSet<int> skipped = [];
            for (var row = 0; row < files.Count; row++) {
                if (!FileList.IsItemChecked(row)) {
                    skipped.Add(files[row].Index);
                }
            }

            return skipped.Count > 0 ? skipped : null;
        }
    }

    /// <summary>The user's choice, once the dialog closed with OK.</summary>
    public AddChoice Choice => new(Folder, SkippedFiles);

    /// <summary>
    /// The dialog's title: "Add torrent: Ubuntu 24.04", or with its position when several are added together,
    /// "Add torrent 2 of 3: Ubuntu 24.04".
    /// </summary>
    public static string TitleFor(AddPrompt prompt) {
        ArgumentNullException.ThrowIfNull(prompt);

        return prompt.Count > 1
            ? _("Add torrent {0} of {1}: {2}", prompt.Position, prompt.Count, prompt.Name)
            : _("Add torrent: {0}", prompt.Name);
    }

    /// <summary>Browse: picks the folder to save in, starting from the one in the field.</summary>
    internal void Browse() {
        using var picker = new DirDialog(this, _("Choose where to save the torrent"), Folder);
        if (ShowModalDialog(picker) == StandardId.Ok && !String.IsNullOrWhiteSpace(picker.Path)) {
            FolderField.Value = picker.Path;
        }

        FolderField.SetFocus();
    }

    /// <summary>
    /// Whether OK can close the dialog: there's a folder, and for a torrent file at least one file is checked.
    /// When not, says what's missing and puts the focus there.
    /// </summary>
    internal bool TryAccept() {
        if (Folder.Length == 0) {
            Announcer.Announce(_("Choose a folder to save in."), AnnouncementPriority.Medium);
            FolderField.SetFocus();
            return false;
        }

        if (FileList is { ItemCount: > 0 } list
            && Enumerable.Range(0, (int)list.ItemCount).All(row => !list.IsItemChecked(row))) {
            Announcer.Announce(_("Choose at least one file to download."), AnnouncementPriority.Medium);
            list.SetFocus();
            return false;
        }

        return true;
    }

    /// <summary>
    /// Makes the list wide enough for its paths and sizes and tall enough for up to ten files, measured from the
    /// rows themselves, so it scales with the DPI.
    /// </summary>
    private void FitListToRows(IReadOnlyList<TorrentFileEntry> files) {
        if (FileList is null || !FileList.TryGetItemRect(0, out var row)) {
            return;
        }

        var padding = FromDip(40);
        var widestPath = files.Max(file => GetTextExtent(file.Path).Width);
        var pathWidth = Math.Min(widestPath, GetTextExtent(new string('x', 80)).Width) + padding;
        var widestSize = files.Max(file => GetTextExtent(Formatting.Size(file.Size)).Width) + FromDip(16);
        // Set exactly, from the text: a column made with "fit the heading" while it was the last one fills the
        // list's whole width.
        var headingPadding = FromDip(24);
        FileList.SetColumnWidth(0, Math.Max(pathWidth, GetTextExtent(_("File")).Width + headingPadding));
        FileList.SetColumnWidth(1, Math.Max(widestSize, GetTextExtent(_("Size")).Width + headingPadding));

        // One row more for the headings, and half a row to keep the last row clear of the edge.
        var rows = Math.Min(files.Count, VisibleFileRows) + 1;
        var width = FileList.GetColumnWidth(0) + FileList.GetColumnWidth(1) + FromDip(24);
        FileList.MinSize = new Size(width, (row.Height * rows) + (row.Height / 2));
    }
}
