using WxKit;
using static WxKit.Gettext;
using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Ui;

/// <summary>
/// The question Ondine asks once, on its first start: set up VPN protection, which opens Settings on its VPN
/// protection page, or not now. Escape and the close button mean Not now. The kill switch is off until the user
/// turns it on. When the settings file couldn't be read, VPN protection is on instead and blocks every torrent, and
/// the question says so.
/// </summary>
internal static class FirstRunPrompt {
    /// <summary>What the question says, in two sentences.</summary>
    public static string Message => _(
        "With VPN protection on, torrents connect only through your VPN, and stop the moment the VPN drops. Do you "
        + "want to set it up now?");

    /// <summary>What the question says when the settings couldn't be read, in two sentences.</summary>
    public static string UnreadableMessage => _(
        "Ondine couldn't read its settings, so VPN protection is on and torrents wait until you choose your VPN "
        + "adapter. Do you want to choose it now?");

    /// <summary>The question, not shown. On Windows its custom labels make it a native task dialog.</summary>
    /// <param name="parent">The window it's shown over.</param>
    /// <param name="settingsUnreadable">Whether the settings file couldn't be read, so VPN protection is on.</param>
    public static MessageDialog Create(Window? parent, bool settingsUnreadable = false) {
        var dialog = new MessageDialog(
            parent,
            settingsUnreadable ? UnreadableMessage : Message,
            App.Name,
            MessageDialogStyle.Ok | MessageDialogStyle.Cancel
                | (settingsUnreadable ? MessageDialogStyle.IconWarning : MessageDialogStyle.IconQuestion)
                | MessageDialogStyle.Center
        );
        dialog.OkLabel = _("&Set up VPN protection");
        dialog.CancelLabel = _("&Not now");
        return dialog;
    }

    /// <summary>Whether the id of the button that closed the question means "Set up VPN protection".</summary>
    public static bool WantsSetup(int id) => id == StandardId.Ok;
}
