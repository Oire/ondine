using App = Oire.Ondine.Utils.Constants.App;

namespace Oire.Ondine.Services;

/// <summary>
/// The Start-menu shortcut Windows needs for Ondine's notifications, which carries <see cref="App.AppUserModelId"/>.
/// </summary>
/// <remarks>
/// wxWidgets creates the shortcut when the path it's given doesn't exist, pointing at the running exe, and rewrites
/// one with another AppUserModelID. Passing it the absolute path of the one the installer made is what keeps
/// Windows from getting a second shortcut.
/// </remarks>
internal static class ToastShortcut {
    /// <summary>
    /// The shortcut in the all-users Programs folder when it exists (Ondine was installed for everyone), otherwise
    /// the one in the user's own Programs folder.
    /// </summary>
    /// <param name="commonPrograms">The all-users Start menu's Programs folder.</param>
    /// <param name="userPrograms">The user's Start menu's Programs folder.</param>
    /// <param name="exists">Whether a file exists.</param>
    public static string Resolve(string commonPrograms, string userPrograms, Func<string, bool> exists) {
        ArgumentNullException.ThrowIfNull(commonPrograms);
        ArgumentNullException.ThrowIfNull(userPrograms);
        ArgumentNullException.ThrowIfNull(exists);

        if (commonPrograms.Length > 0) {
            var common = Path.Combine(commonPrograms, App.ToastShortcutPath);
            if (exists(common)) {
                return common;
            }
        }

        return Path.Combine(userPrograms, App.ToastShortcutPath);
    }

    /// <summary>The shortcut on this computer, from Windows' own Programs folders.</summary>
    public static string Resolve() => Resolve(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        File.Exists
    );
}
