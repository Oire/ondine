using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// One window of <see cref="WindowCatalog"/>, as a user sees it: a window type, opened on one page when it has
/// several.
/// </summary>
/// <param name="Name">The entry's name, for test messages and screenshot files: "SettingsDialog-Connection".</param>
/// <param name="Type">The window's class.</param>
/// <param name="Build">Makes the window over the catalog's fakes, not shown.</param>
internal sealed record WindowEntry(string Name, Type Type, Func<WindowCatalog, TopLevelWindow> Build) {
    public override string ToString() => Name;
}
