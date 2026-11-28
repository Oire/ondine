using AwesomeAssertions;
using WxKit;

namespace Oire.Ondine.Tests.Ui;

/// <summary>
/// Every window, shown at the size it first opens at, has no <see cref="LayoutProblem"/>: in English, in German,
/// whose words run longest, and in Hebrew, right to left.
/// </summary>
public sealed class LayoutTests {
    public static TheoryData<string, string> Windows() => WindowCatalog.NamesIn("en", "de", "he");

    [Theory]
    [MemberData(nameof(Windows))]
    public Task EveryWindow_HasNoOverlappingClippedOrStrayControl(string language, string window) =>
        WindowCatalog.Run(window, language, show: true, (entry, built) =>
            LayoutInspector.Inspect(built, $"{entry.Name} ({language})").Select(static problem => problem.ToString())
                .Should().BeEmpty());

    [Fact]
    public Task TheInspector_FindsOverlapsStrayControlsClippedLabelsAndControlsWithNoSize() =>
        Gui.WithFrame(async frame => {
            // Placed by hand, wrongly, on purpose: each control has one of the problems the inspector looks for.
            var panel = new Panel(frame);
            frame.ClientSize = frame.FromDip(new Size(400, 300));
            panel.SetSize(0, 0, frame.ClientSize.Width, frame.ClientSize.Height);
            var first = new Button(panel, "&First");
            var second = new Button(panel, "&Second");
            first.SetSize(10, 10, first.BestSize.Width, first.BestSize.Height);
            second.SetSize(20, 15, second.BestSize.Width, second.BestSize.Height);
            var stray = new CheckBox(panel, "S&tray");
            stray.SetSize(panel.ClientSize.Width - 10, 200, stray.BestSize.Width, stray.BestSize.Height);
            var clipped = new StaticText(panel, "A label much longer than the room it was given");
            clipped.SetSize(10, 120, clipped.BestSize.Width / 2, clipped.BestSize.Height);
            var empty = new TextCtrl(panel, "");
            empty.SetSize(10, 160, 0, 20);
            new LiveRegion(panel).SetSize(0, 0, 0, 0);
            frame.Show();
            await Gui.WaitUntil(() => frame.IsShownOnScreen);

            var problems = LayoutInspector.Inspect(frame, "Test frame")
                .Select(static problem => problem.ToString()).ToList();

            problems.Should().HaveCount(4, String.Join("\n", problems));
            problems.Should().ContainMatch("Test frame: Button \"&First\" overlaps Button \"&Second\"*");
            problems.Should().ContainMatch("Test frame: CheckBox \"S&tray\" reaches outside Panel*");
            problems.Should()
                .ContainMatch("Test frame: StaticText \"A label much longer*\" is narrower than its text*");
            // Named after the label made just before it, as a screen reader names it.
            problems.Should().ContainMatch("Test frame: TextCtrl \"A label much longer*\" has no size*");
        });
}
