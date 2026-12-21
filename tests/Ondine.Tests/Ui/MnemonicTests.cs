using AwesomeAssertions;
using Oire.Ondine.Tests.Localization;
using Oire.Ondine.Ui;
using Oire.Ondine.Utils;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Mnemonics are unique on every menu level (the context menu and the tray menu included) and among the labels,
/// buttons and check boxes of every window and tab, and every button and check box has one, in every language
/// Ondine ships. A duplicate makes Alt and the letter move between two controls instead of acting, in that language
/// only. These tests stand in for opening every window once in each language. They also keep
/// <see cref="WindowCatalog"/> whole, for every test that goes through it.
/// </summary>
public sealed class MnemonicTests {
    public static TheoryData<string> Languages() => new(LanguageList.SupportedCodes);

    public static TheoryData<string, string> WindowsInEveryLanguage() =>
        WindowCatalog.NamesIn([.. LanguageList.SupportedCodes]);

    [Fact]
    public void TheCatalog_HasEveryWindowClassOfOndine() {
        var windows = typeof(MainWindow).Assembly.GetTypes()
            .Where(static type => !type.IsAbstract
                && (type.IsSubclassOf(typeof(Frame)) || type.IsSubclassOf(typeof(Dialog))));

        WindowCatalog.Entries.Select(static entry => entry.Type).Distinct().Should().BeEquivalentTo(windows,
            "a new window joins WindowCatalog, so its mnemonics, labels, direction and layout are checked too");
    }

    [Fact]
    public Task TheCatalog_OpensEveryTabOfEveryWindow() => Gui.Run(async () => {
        var catalog = new WindowCatalog();
        try {
            Dictionary<Type, (int Count, HashSet<int> Opened)> tabs = [];
            foreach (var entry in WindowCatalog.Entries) {
                var window = catalog.Build(entry);
                foreach (var notebook in WindowTree.Visible(window).OfType<Notebook>()) {
                    var known = tabs.TryGetValue(entry.Type, out var seen) ? seen.Opened : [];
                    known.Add(notebook.SelectedIndex);
                    tabs[entry.Type] = (notebook.Pages.Count, known);
                }
            }

            tabs.Should().ContainKeys(typeof(DetailsDialog), typeof(SettingsDialog));
            foreach (var (type, (count, opened)) in tabs) {
                opened.Should().BeEquivalentTo(Enumerable.Range(0, count), $"every tab of {type.Name} has an entry");
            }
        } finally {
            await catalog.CloseAsync();
        }
    });

    [Theory]
    [MemberData(nameof(Languages))]
    public Task EveryMenuLevel_GivesEachItemAMnemonicOfItsOwn(string language) => Gui.Run(async () => {
        using var scope = new InterfaceLanguageScope();
        WindowCatalog.UseLanguage(language);
        using var fixture = new MainWindowFixture();
        var host = fixture.CreateHost();
        var window = host.Create();
        window.TorrentList.StopUpdating();
        var tray = new TrayIcon(host, fixture.Service, fixture.KillSwitch, static () => false,
            new Services.FakeTrayShell());
        try {
            List<MenuLevel> levels = [.. window.MenuLevels, tray.MenuLevel];
            levels.Select(static level => level.Name).Should().Contain(["Menu bar", "Context menu", "Tray menu"]);

            foreach (var level in levels) {
                var labels = String.Join(", ", level.Labels);
                var mnemonics = level.Labels.Select(ColumnsDialogTests.Mnemonic).ToList();
                mnemonics.Should().NotContainNulls(
                    $"every item on {level.Name} has a mnemonic in {language}: {labels}");
                mnemonics.Should().OnlyHaveUniqueItems($"the mnemonics on {level.Name} differ in {language}: {labels}");
            }
        } finally {
            tray.Dispose();
            window.Dispose();
        }

        await Gui.WaitUntil(() => window.IsDisposed);
    });

    [Theory]
    [MemberData(nameof(Languages))]
    public Task TheMainWindowsControls_TakeNoLetterOfTheMenuBar(string language) =>
        WindowCatalog.Run("MainWindow", language, show: false, (entry, built) => {
            var window = (MainWindow)built;
            var menuBar = window.MenuLevels.Single(static level => level.Name == "Menu bar").Labels
                .Select(ColumnsDialogTests.Mnemonic).ToHashSet();
            var captions = WindowTree.Visible(window).Where(WindowTree.HasCaption)
                .Select(static control => control.Label).ToList();

            // A control holding a menu title's letter would take Alt and that letter from the menu bar.
            captions.Should().Contain([window.ShowLabel, window.AddButton.Label, window.ListLabel]);
            ColumnsDialogTests.Mnemonic(window.ShowLabel).Should().NotBeNull();
            ColumnsDialogTests.Mnemonic(window.ListLabel).Should().NotBeNull("Alt and a letter reach the list too");
            ColumnsDialogTests.Mnemonic(window.AddButton.Label).Should().NotBeNull();
            captions.Where(caption => ColumnsDialogTests.Mnemonic(caption) is { } letter && menuBar.Contains(letter))
                .Should().BeEmpty($"the main window's controls leave the menu bar's letters alone in {language}");
        });

    [Theory]
    [MemberData(nameof(WindowsInEveryLanguage))]
    public Task EveryWindow_GivesEachCaptionItsOwnMnemonic_AndEveryButtonAndCheckBoxOne(
        string language, string window) =>
        WindowCatalog.Run(window, language, show: false, (entry, built) => {
            var controls = WindowTree.Visible(built).Where(WindowTree.HasCaption).ToList();

            var duplicates = controls
                .Select(static control => (control.Label, Mnemonic: ColumnsDialogTests.Mnemonic(control.Label)))
                .Where(static caption => caption.Mnemonic is not null)
                .GroupBy(static caption => caption.Mnemonic)
                .Where(static group => group.Count() > 1)
                .Select(static group => String.Join(" / ", group.Select(static caption => caption.Label)));
            duplicates.Should().BeEmpty($"each control of {entry.Name} in {language} has a letter of its own");

            controls
                .Where(static control =>
                    control is Button or CheckBox or RadioButton && !WindowTree.IsStockButton(control))
                .Where(static control => ColumnsDialogTests.Mnemonic(control.Label) is null)
                .Select(WindowTree.Describe)
                .Should().BeEmpty(
                    $"every button and check box of {entry.Name} in {language} is reached by Alt and a letter");
        });
}
