using AwesomeAssertions;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// <see cref="ReleaseNotesFormatter"/>: Markdown and HTML release notes become plain text a screen reader reads
/// without markup.
/// </summary>
public class ReleaseNotesFormatterTests {
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  \n\t ")]
    public void NoNotes_AreEmpty(string? notes) {
        ReleaseNotesFormatter.ToPlainText(notes).Should().BeEmpty();
    }

    [Fact]
    public void Markdown_LosesItsMarkup_AndKeepsItsLines() {
        const string notes = """
            # Ondine 1.1.0

            ## New

            * **Faster** starts, _and_ a *quieter* tray
            + `Ctrl+V` adds [magnet links](https://ondine.oire.dev/manual)
            - See <https://ondine.oire.dev>

            ---

            > Thanks to everyone who tested\!
            ```
            code
            ```
            ~~Old~~ text with snake_case_names kept
            """;

        ReleaseNotesFormatter.ToPlainText(notes).Should().Be("""
            Ondine 1.1.0

            New

            - Faster starts, and a quieter tray
            - Ctrl+V adds magnet links
            - See https://ondine.oire.dev

            Thanks to everyone who tested!

            code

            Old text with snake_case_names kept
            """.Replace("\r\n", "\n", StringComparison.Ordinal));
    }

    [Fact]
    public void Html_BecomesLines_WithEntitiesDecoded() {
        const string notes = """
            <h2>What&#39;s new</h2>
            <ul>
              <li><strong>Faster</strong> starts</li>
              <li>Fixed &lt;Ctrl+V&gt; &amp; drops</li>
            </ul>
            <p>Read the <a href="https://ondine.oire.dev">manual</a>.<br>Thanks!</p>
            <script>alert(1)</script>
            """;

        ReleaseNotesFormatter.ToPlainText(notes).Should().Be(
            "What's new\n\n- Faster starts\n- Fixed <Ctrl+V> & drops\n\nRead the manual.\nThanks!");
    }

    [Fact]
    public void WindowsLineEndings_BecomeOneKind() {
        ReleaseNotesFormatter.ToPlainText("One\r\nTwo\rThree").Should().Be("One\nTwo\nThree");
    }

    [Fact]
    public void SeveralEmptyLines_BecomeOne() {
        ReleaseNotesFormatter.ToPlainText("One\n\n\n\nTwo").Should().Be("One\n\nTwo");
    }
}
