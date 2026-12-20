using WxKit;
using static WxKit.Gettext;

namespace Oire.Ondine.Ui;

/// <summary>
/// View, then Columns: a checkable list of the torrent list's columns, with Move up and Move down, then OK and
/// Cancel. It changes nothing itself; on OK the main window saves <see cref="VisibleColumns"/> and rebuilds its
/// list. Name can't be hidden or moved.
/// </summary>
internal sealed class ColumnsDialog: Dialog {
    private readonly ColumnChoices _choices;
    private bool _updating;

    /// <param name="parent">The main window.</param>
    /// <param name="visible">The columns the list shows now, in order.</param>
    public ColumnsDialog(Window parent, IEnumerable<ColumnId> visible)
        : base(parent, _("Columns"), style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _choices = new ColumnChoices(visible);

        // Made first, so it isn't the label before any control.
        Announcer = new Announcer(new LiveRegion(this));

        var label = new StaticText(this, _("&Columns to show:"));
        ColumnList = new ListView(
            this,
            style: ListCtrlStyle.Report | ListCtrlStyle.SingleSelection | ListCtrlStyle.NoHeader
        );
        // Screen readers don't take a list's name from the label before it.
        ColumnList.SetAccessibleName(_("Columns to show"));
        ColumnList.HasCheckBoxes = true;
        ColumnList.AppendColumn(_("Column"), width: Columns.FitHeading);
        Fill();
        FitListToRows();

        var moveUp = new Button(this, _("Move &up"));
        var moveDown = new Button(this, _("Move &down"));
        moveUp.Click += (_, _) => MoveUp();
        moveDown.Click += (_, _) => MoveDown();
        ColumnList.ItemChecked += (_, e) => OnChecked((int)e.Index, isChecked: true);
        ColumnList.ItemUnchecked += (_, e) => OnChecked((int)e.Index, isChecked: false);

        var buttons = new StdDialogButtonSizer();
        var ok = new Button(this, id: StandardId.Ok);
        buttons.AddButton(ok);
        buttons.AddButton(new Button(this, id: StandardId.Cancel));
        buttons.Realize();
        ok.SetDefault();

        var gap = FromDip(8);
        var moves = new BoxSizer(Orientation.Vertical);
        moves.Add(moveUp, SizerFlags.Default.Expand().Border(Direction.Bottom, gap));
        moves.Add(moveDown, SizerFlags.Default.Expand());

        var body = new BoxSizer(Orientation.Horizontal);
        body.Add(ColumnList, new SizerFlags(1).Expand().Border(Direction.Right, gap));
        body.Add(moves, SizerFlags.Default);

        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(label, SizerFlags.Default.Border(Direction.Left | Direction.Right | Direction.Top, gap));
        sizer.Add(body, new SizerFlags(1).Expand().Border(Direction.All, gap));
        var sides = Direction.Left | Direction.Right;
        sizer.Add(buttons, SizerFlags.Default.Expand().Border(sides | Direction.Bottom, gap));
        Sizer = sizer;
        Fit();
        CenterOnParent();

        ColumnList.FocusedItem = 0;
        ColumnList.Select(0);
        ColumnList.SetFocus();
    }

    /// <summary>The columns to show, in order, as the dialog has them now.</summary>
    public IReadOnlyList<ColumnId> VisibleColumns => _choices.VisibleColumns;

    /// <summary>Every column, in the dialog's order, with whether it's shown.</summary>
    public IReadOnlyList<ColumnChoice> Items => _choices.Items;

    /// <summary>The list of columns.</summary>
    internal ListView ColumnList { get; }

    /// <summary>What the dialog tells screen readers after a move.</summary>
    internal Announcer Announcer { get; }

    /// <summary>Moves the focused column one place up, as Move up does.</summary>
    internal void MoveUp() => Move(up: true);

    /// <summary>Moves the focused column one place down, as Move down does.</summary>
    internal void MoveDown() => Move(up: false);

    /// <summary>
    /// Makes the list tall enough for every row and wide enough for the longest heading, measured from the rows
    /// themselves, so all the columns show without scrolling at any DPI.
    /// </summary>
    private void FitListToRows() {
        if (!ColumnList.TryGetItemRect(0, out var row)) {
            return;
        }

        // The column takes the check box and the padding around the text; the list adds its border, and half a
        // row more keeps the last row clear of the edge.
        var widest = _choices.Items.Max(choice => GetTextExtent(Columns.Heading(choice.Id)).Width);
        var column = widest + FromDip(40);
        ColumnList.SetColumnWidth(0, column);
        ColumnList.MinSize = new Size(column + FromDip(8), (row.Height * _choices.Items.Count) + (row.Height / 2));
    }

    private void Fill() {
        _updating = true;
        try {
            ColumnList.DeleteAllItems();
            for (var index = 0; index < _choices.Items.Count; index++) {
                var choice = _choices.Items[index];
                ColumnList.InsertItem(index, Columns.Heading(choice.Id));
                ColumnList.CheckItem(index, choice.IsVisible);
            }

            ColumnList.SetColumnWidth(0, Columns.FitHeading);
        } finally {
            _updating = false;
        }
    }

    /// <summary>Puts the row at <paramref name="index"/> back as <see cref="_choices"/> has it.</summary>
    private void ShowRow(int index) {
        _updating = true;
        try {
            var choice = _choices.Items[index];
            ColumnList.SetItemText(index, Columns.Heading(choice.Id));
            ColumnList.CheckItem(index, choice.IsVisible);
        } finally {
            _updating = false;
        }
    }

    private void OnChecked(int index, bool isChecked) {
        if (_updating || index < 0 || index >= _choices.Items.Count) {
            return;
        }

        if (!_choices.SetVisible(index, isChecked)) {
            // Name stays shown: its box goes back on.
            ShowRow(index);
            Announcer.Announce(
                _("{0} can't be hidden", Columns.Heading(_choices.Items[index].Id)),
                AnnouncementPriority.Medium
            );
        }
    }

    private void Move(bool up) {
        var from = (int)ColumnList.FocusedItem;
        if (from < 0) {
            return;
        }

        var heading = Columns.Heading(_choices.Items[from].Id);
        var to = up ? _choices.MoveUp(from) : _choices.MoveDown(from);

        if (to == from) {
            var message = _choices.Items[from].Id == ColumnId.Name
                ? _("{0} always comes first", heading)
                : up ? _("{0} is already at the top", heading) : _("{0} is already at the bottom", heading);
            Announcer.Announce(message, AnnouncementPriority.Medium);
            return;
        }

        ShowRow(from);
        ShowRow(to);

        // The focus follows the moved column, so pressing the button again moves it further.
        ColumnList.Select(from, select: false);
        ColumnList.FocusedItem = to;
        ColumnList.Select(to);
        Announcer.Announce(_("{0} moved to position {1}", heading, to + 1), AnnouncementPriority.Medium);
    }
}
