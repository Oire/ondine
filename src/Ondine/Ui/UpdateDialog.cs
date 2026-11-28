using System.Globalization;
using Oire.Ondine.Services;
using Serilog;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// Update available: the new version, its release notes in a read-only field, Install now and Later. Install now
/// downloads the installer with a labeled progress gauge, its percentage announced every 25 %, then starts it; the
/// main window then closes Ondine through its normal exit path (<see cref="InstallerStarted"/>). Later, Escape and
/// the close box close the dialog, canceling a download under way.
/// </summary>
internal sealed class UpdateDialog: Dialog {
    /// <summary>How far apart the announced percentages are.</summary>
    internal const int AnnouncementStep = 25;

    private static readonly ILogger Logger = Log.ForContext<UpdateDialog>();

    private readonly IUpdateService _updates;
    private readonly UpdateInfo _update;
    private CancellationTokenSource? _download;
    private int _announced;

    /// <param name="parent">The main window.</param>
    /// <param name="updates">Downloads and starts the installer.</param>
    /// <param name="update">The update the check found.</param>
    /// <param name="installedVersion">This copy's version.</param>
    public UpdateDialog(Window parent, IUpdateService updates, UpdateInfo update, string installedVersion)
        // The version is in the title, which is what a screen reader reads first, before the focus lands on the notes.
        : base(parent, _("Update available: Ondine {0}", update?.Version ?? ""),
            style: DialogStyle.Default | DialogStyle.ResizeBorder) {
        _updates = updates ?? throw new ArgumentNullException(nameof(updates));
        _update = update ?? throw new ArgumentNullException(nameof(update));
        ArgumentNullException.ThrowIfNull(installedVersion);

        // Made first, so it isn't the label before any control.
        Announcer = new Announcer(new LiveRegion(this));

        var gap = FromDip(8);
        MessageText = new StaticText(this, _("Ondine {0} is available. You have version {1}.", update.Version,
            installedVersion));
        SizeText = update.Size > 0
            ? new StaticText(this, _("Download size: {0}", Formatting.Size(update.Size)))
            : null;

        var notesLabel = new StaticText(this, _("&Release notes:"));
        var notes = update.ReleaseNotes.Length > 0
            ? update.ReleaseNotes
            : _("There are no release notes for this version.");
        NotesField = new TextCtrl(this, notes, style: TextCtrlStyle.ReadOnly | TextCtrlStyle.MultiLine);
        NotesField.MinSize = new Size(GetTextExtent(new string('x', 60)).Width, GetTextExtent("x").Height * 12);

        // Shown only while the installer downloads; the label names the gauge for screen readers.
        ProgressLabel = new StaticText(this, _("Download progress:"));
        ProgressGauge = new Gauge(this, 100);

        // Neither is a stock button, so each has a mnemonic; Later is the button Escape and the close box press.
        InstallButton = new Button(this, _("&Install now"));
        LaterButton = new Button(this, _("&Later"));
        var buttons = new StdDialogButtonSizer { AffirmativeButton = InstallButton, CancelButton = LaterButton };
        buttons.Realize();
        InstallButton.SetDefault();
        EscapeId = LaterButton.Id;

        InstallButton.Click += async (_, _) => await InstallAsync().ConfigureAwait(true);
        LaterButton.Click += (_, _) => Later();

        var sides = Direction.Left | Direction.Right;
        var sizer = new BoxSizer(Orientation.Vertical);
        sizer.Add(MessageText, SizerFlags.Default.Border(sides | Direction.Top, gap));
        if (SizeText is not null) {
            sizer.Add(SizeText, SizerFlags.Default.Border(sides | Direction.Top, gap));
        }

        sizer.Add(notesLabel, SizerFlags.Default.Border(sides | Direction.Top, gap));
        sizer.Add(NotesField, new SizerFlags(1).Expand().Border(sides | Direction.Top, gap));
        sizer.Add(ProgressLabel, SizerFlags.Default.Border(sides | Direction.Top, gap));
        sizer.Add(ProgressGauge, SizerFlags.Default.Expand().Border(sides | Direction.Top, gap));
        sizer.Add(buttons, SizerFlags.Default.Expand().Border(Direction.All, gap));
        Sizer = sizer;

        ProgressLabel.Hide();
        ProgressGauge.Hide();
        Fit();
        MinSize = Size;
        CenterOnParent();
        NotesField.SetFocus();
    }

    /// <summary>"Ondine 1.0.1 is available. You have version 1.0.0."</summary>
    internal StaticText MessageText { get; }

    /// <summary>The installer's size, or null when the appcast doesn't give one.</summary>
    internal StaticText? SizeText { get; }

    /// <summary>The release notes, read-only.</summary>
    internal TextCtrl NotesField { get; }

    /// <summary>The label of <see cref="ProgressGauge"/>.</summary>
    internal StaticText ProgressLabel { get; }

    /// <summary>How much of the installer has arrived, in percent; shown while it downloads.</summary>
    internal Gauge ProgressGauge { get; }

    internal Button InstallButton { get; }

    internal Button LaterButton { get; }

    /// <summary>What the dialog tells screen readers about the download.</summary>
    internal Announcer Announcer { get; }

    /// <summary>
    /// True once the installer has started and waits for Ondine to close: the main window then exits through its
    /// normal path.
    /// </summary>
    public bool InstallerStarted { get; private set; }

    /// <summary>Whether the installer is downloading now.</summary>
    internal bool IsDownloading => _download is not null;

    /// <summary>Shows the error box; tests replace it, so nothing waits for a click.</summary>
    internal Func<Dialog, int> ShowModalDialog { get; set; } = static dialog => dialog.ShowModal();

    /// <summary>
    /// The next percentage to announce once <paramref name="fraction"/> of the installer has arrived, when it reached
    /// a step of <see cref="AnnouncementStep"/> past <paramref name="announced"/>; null otherwise.
    /// </summary>
    internal static int? NextAnnouncement(int announced, double fraction) {
        if (!Double.IsFinite(fraction)) {
            return null;
        }

        var percent = (int)Math.Floor(Math.Clamp(fraction, 0, 1) * 100);
        var step = percent / AnnouncementStep * AnnouncementStep;
        return step > announced ? step : null;
    }

    /// <summary>Install now: downloads the installer, starts it and closes the dialog, or says why it couldn't.</summary>
    internal async Task InstallAsync() {
        if (_download is not null) {
            return;
        }

        using var download = new CancellationTokenSource();
        _download = download;
        ShowDownloading();
        Announcer.Announce(_("Downloading the update"), AnnouncementPriority.Medium);

        bool started;
        try {
            started = await _updates.DownloadAndInstallAsync(_update, new Progress<double>(ShowProgress),
                download.Token).ConfigureAwait(true);
        } catch (OperationCanceledException) {
            // Later, or the close box: the dialog is closing.
            return;
        } catch (Exception ex) {
            Logger.Error(ex, "Installing update {Version} failed", _update.Version);
            started = false;
        } finally {
            _download = null;
        }

        if (IsDestroyed) {
            return;
        }

        if (started) {
            InstallerStarted = true;
            Finish(InstallButton.Id);
            return;
        }

        ShowReady();
        using var box = new MessageDialog(this,
            _("The update couldn't be downloaded or wasn't signed by Oire, so nothing was installed. Try again later."),
            App.Name, MessageDialogStyle.Ok | MessageDialogStyle.IconError | MessageDialogStyle.Center);
        ShowModalDialog(box);
        InstallButton.SetFocus();
    }

    /// <summary>
    /// Shows that <paramref name="fraction"/> of the installer has arrived, and announces each step of
    /// <see cref="AnnouncementStep"/> percent it passes.
    /// </summary>
    internal void ShowProgress(double fraction) {
        if (IsDestroyed || !Double.IsFinite(fraction)) {
            return;
        }

        ProgressGauge.Value = (int)Math.Floor(Math.Clamp(fraction, 0, 1) * 100);
        if (NextAnnouncement(_announced, fraction) is { } step) {
            _announced = step;
            var percent = (step / 100.0).ToString("P0", CultureInfo.CurrentCulture);
            Announcer.Announce(_("{0} downloaded", percent), AnnouncementPriority.Medium);
        }
    }

    /// <summary>The dialog as it is while the installer downloads: the gauge shown, Install now off.</summary>
    internal void ShowDownloading() {
        _announced = 0;
        ProgressGauge.Value = 0;
        InstallButton.IsEnabled = false;
        ProgressLabel.Show();
        ProgressGauge.Show();
        Grow();
    }

    /// <summary>Later, Escape and the close box: cancels a download under way, then closes.</summary>
    private void Later() {
        _download?.Cancel();
        Finish(LaterButton.Id);
    }

    /// <summary>The dialog as it opened: no gauge, Install now on.</summary>
    private void ShowReady() {
        ProgressLabel.Hide();
        ProgressGauge.Hide();
        InstallButton.IsEnabled = true;
        Layout();
    }

    /// <summary>Lays the dialog out again, made bigger if what's shown now doesn't fit.</summary>
    private void Grow() {
        Layout();
        var best = BestSize;
        var size = Size;
        if (best.Width > size.Width || best.Height > size.Height) {
            Size = new Size(Math.Max(best.Width, size.Width), Math.Max(best.Height, size.Height));
            Layout();
        }
    }

    private void Finish(int id) {
        if (IsModal) {
            EndModal(id);
        } else {
            Hide();
        }
    }
}
