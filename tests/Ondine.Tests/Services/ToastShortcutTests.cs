using AwesomeAssertions;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary><see cref="ToastShortcut"/>: the installer's Start-menu shortcut, which toasts need.</summary>
public sealed class ToastShortcutTests {
    private const string Common = @"C:\ProgramData\Microsoft\Windows\Start Menu\Programs";
    private const string User = @"C:\Users\Someone\AppData\Roaming\Microsoft\Windows\Start Menu\Programs";

    [Fact]
    public void TheAllUsersShortcut_WhenItExists() {
        List<string> asked = [];

        var path = ToastShortcut.Resolve(Common, User, candidate => {
            asked.Add(candidate);
            return candidate.StartsWith(Common, StringComparison.Ordinal);
        });

        path.Should().Be(Common + @"\Oire\Ondine.lnk");
        asked.Should().Equal(Common + @"\Oire\Ondine.lnk");
    }

    [Fact]
    public void TheUsersOwnShortcut_Otherwise() {
        var path = ToastShortcut.Resolve(Common, User, static _ => false);

        path.Should().Be(User + @"\Oire\Ondine.lnk", "wxWidgets makes it there if it's missing");
    }

    [Fact]
    public void TheUsersOwnShortcut_WhenThereIsNoAllUsersFolder() {
        var path = ToastShortcut.Resolve("", User, static _ => true);

        path.Should().Be(User + @"\Oire\Ondine.lnk");
    }

    [Fact]
    public void ThePath_IsAlwaysAbsolute() {
        // A relative one would be taken from the Start menu's own folder, not its Programs folder.
        Path.IsPathFullyQualified(ToastShortcut.Resolve()).Should().BeTrue();
    }
}
