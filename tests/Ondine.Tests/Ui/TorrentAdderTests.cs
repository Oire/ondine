using AwesomeAssertions;
using Oire.Ondine.Engine;
using Oire.Ondine.Services;
using Oire.Ondine.Ui;

namespace Oire.Ondine.Tests.Ui;

public class TorrentAdderTests {
    private const string Folder = @"C:\Downloads";
    private const string Ubuntu = "magnet:?xt=urn:btih:0123456789abcdef0123456789abcdef01234567&dn=Ubuntu+24.04";
    private const string Debian = "magnet:?xt=urn:btih:89abcdef0123456789abcdef0123456789abcdef";

    private readonly FakeTorrentService _service = new();

    private static ParsedInput Input(int ignored, params AddRequest[] requests) => new(requests, ignored, false);

    private static ParsedInput Input(params AddRequest[] requests) => Input(0, requests);

    [Fact]
    public async Task EveryTorrent_IsAddedToTheFolder_AndTheFirstGetsTheFocus() {
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(
            Input(AddRequest.Magnet(Ubuntu), AddRequest.TorrentFile(@"C:\Torrents\fedora.torrent"),
                AddRequest.Magnet(Debian)),
            Folder
        );

        summary.Added.Select(static result => result.Name).Should().Equal("Ubuntu 24.04", "fedora", "Magnet");
        summary.AlreadyPresent.Should().BeEmpty();
        summary.Refused.Should().BeEmpty();
        summary.FocusId.Should().Be("added-1");
        _service.AddCalls.Should().Equal(
            new AddCall(AddRequestKind.Magnet, Ubuntu, Folder, null),
            new AddCall(AddRequestKind.TorrentFile, @"C:\Torrents\fedora.torrent", Folder, null),
            new AddCall(AddRequestKind.Magnet, Debian, Folder, null)
        );
        _service.FilesRead.Should().BeEmpty("without the dialog a torrent file isn't read first");
        AddMessages.Announcement(summary).Should().Be("Added 3 torrents");
    }

    [Fact]
    public async Task AMixture_SortsTheAddedFromTheDuplicatesAndTheInvalid_AndCountsTheIgnored() {
        _service.OnAdd = static call => call.Value switch {
            Debian => AddResult.AlreadyPresent("debian", "Debian 13"),
            @"C:\bad.torrent" => AddResult.Invalid("bad.torrent isn't a valid torrent file."),
            _ => AddResult.Added("ubuntu", "Ubuntu 24.04"),
        };
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(
            Input(2, AddRequest.Magnet(Debian), AddRequest.TorrentFile(@"C:\bad.torrent"), AddRequest.Magnet(Ubuntu)),
            Folder
        );

        summary.Added.Select(static result => result.Id).Should().Equal("ubuntu");
        summary.AlreadyPresent.Select(static result => result.Id).Should().Equal("debian");
        summary.Refused.Select(static result => result.Reason).Should().Equal("bad.torrent isn't a valid torrent file.");
        summary.Ignored.Should().Be(2);
        summary.FocusId.Should().Be("ubuntu", "the first torrent added gets the focus, not a duplicate before it");
        AddMessages.Announcement(summary).Should().Be(
            "Added Ubuntu 24.04. Already in the list: Debian 13. 2 items were not torrents and were skipped");
        AddMessages.Problems(summary).Should().Be("bad.torrent isn't a valid torrent file.");
    }

    [Fact]
    public async Task OnlyDuplicates_FocusTheTorrentAlreadyInTheList() {
        _service.OnAdd = static call => call.Value == Ubuntu
            ? AddResult.AlreadyPresent("ubuntu", "Ubuntu 24.04")
            : AddResult.AlreadyPresent("debian", "Debian 13");
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(Input(AddRequest.Magnet(Ubuntu), AddRequest.Magnet(Debian)), Folder);

        summary.Added.Should().BeEmpty();
        summary.FocusId.Should().Be("ubuntu");
        AddMessages.Announcement(summary).Should().Be("2 torrents were already in the list");
    }

    [Fact]
    public async Task NothingUsable_AddsNothing_AndOnlyCountsTheIgnored() {
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(Input(1), Folder);

        _service.AddCalls.Should().BeEmpty();
        summary.Added.Should().BeEmpty();
        summary.FocusId.Should().BeNull();
        summary.IsEmpty.Should().BeFalse("the ignored item is still worth saying");
        AddMessages.Announcement(summary).Should().Be("1 item was not a torrent and was skipped");
        AddMessages.Problems(summary).Should().BeNull();
        (await flow.AddAsync(ParsedInput.Empty, Folder)).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task ATorrentThatDoesNotFit_IsRefused_WithBothSizesAndTheDrive() {
        const long gigabyte = 1024L * 1024 * 1024;
        _service.OnAdd = static call => call.Value == Ubuntu
            ? AddResult.NotEnoughSpace("Ubuntu 24.04", new DiskSpaceShortage(18 * gigabyte, 7 * gigabyte, "D:"))
            : AddResult.Added("debian", "Debian 13");
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(Input(AddRequest.Magnet(Ubuntu), AddRequest.Magnet(Debian)), Folder);

        summary.Refused.Should().ContainSingle().Which.Outcome.Should().Be(AddOutcome.NotEnoughSpace);
        summary.Added.Select(static result => result.Id).Should().Equal("debian");
        summary.FocusId.Should().Be("debian");
        AddMessages.Problems(summary).Should().Be("Not enough disk space for Ubuntu 24.04: needs 18 GB, 7 GB free on D:");
        AddMessages.Announcement(summary).Should().Be("Added Debian 13");
    }

    [Fact]
    public async Task SeveralRefusals_AreListedOnePerLine() {
        _service.OnAdd = static call => AddResult.Invalid($"{Path.GetFileName(call.Value)} isn't a valid torrent file.");
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(
            Input(AddRequest.TorrentFile(@"C:\a.torrent"), AddRequest.TorrentFile(@"C:\b.torrent")), Folder);

        AddMessages.Problems(summary).Should().Be(
            "2 torrents couldn't be added:\na.torrent isn't a valid torrent file.\nb.torrent isn't a valid torrent file.");
        AddMessages.Announcement(summary).Should().BeEmpty();
    }

    [Fact]
    public async Task AServiceThatThrows_RefusesThatTorrent_AndTheOthersAreStillAdded() {
        _service.OnAdd = static call => call.Value.EndsWith("broken.torrent", StringComparison.Ordinal)
            ? throw new InvalidOperationException("The engine is gone.")
            : AddResult.Added("ubuntu", "Ubuntu 24.04");
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(
            Input(AddRequest.TorrentFile(@"C:\broken.torrent"), AddRequest.Magnet(Ubuntu)), Folder);

        summary.Refused.Select(static result => result.Reason).Should().Equal("Can't add broken.torrent.");
        summary.Added.Select(static result => result.Id).Should().Equal("ubuntu");
    }

    [Fact]
    public async Task ThePrompt_IsAskedForEachTorrentInTurn_AndItsChoiceReachesTheService() {
        List<AddPrompt> prompts = [];
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(
            Input(AddRequest.TorrentFile(@"C:\Torrents\fedora.torrent"), AddRequest.Magnet(Ubuntu)),
            Folder,
            prompt => {
                prompts.Add(prompt);
                return prompt.Files is null
                    ? new AddChoice(@"D:\Magnets")
                    : new AddChoice(@"D:\Files", new HashSet<int> { 1 });
            }
        );

        prompts.Should().HaveCount(2);
        prompts[0].Name.Should().Be("fedora");
        prompts[0].Files!.Select(static file => file.Path).Should().Equal(@"Folder\one.bin", @"Folder\two.bin");
        prompts[0].Position.Should().Be(1);
        prompts[0].Count.Should().Be(2);
        prompts[0].Folder.Should().Be(Folder);
        prompts[1].Name.Should().Be("Ubuntu 24.04", "a magnet link is named after its dn parameter");
        prompts[1].Files.Should().BeNull("a magnet link's files aren't known yet");
        prompts[1].Position.Should().Be(2);

        _service.FilesRead.Should().Equal(@"C:\Torrents\fedora.torrent");
        _service.AddCalls.Should().HaveCount(2);
        _service.AddCalls[0].Folder.Should().Be(@"D:\Files");
        _service.AddCalls[0].SkippedFiles.Should().BeEquivalentTo([1]);
        _service.AddCalls[1].Should().Be(new AddCall(AddRequestKind.Magnet, Ubuntu, @"D:\Magnets", null));
        summary.Added.Should().HaveCount(2);
    }

    [Fact]
    public async Task CancelInThePrompt_SkipsOnlyThatTorrent() {
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(
            Input(AddRequest.Magnet(Ubuntu), AddRequest.Magnet(Debian)),
            Folder,
            prompt => prompt.Position == 1 ? null : new AddChoice(Folder)
        );

        _service.AddCalls.Select(static call => call.Value).Should().Equal(Debian);
        summary.Canceled.Should().Be(1);
        summary.Added.Should().ContainSingle();
        AddMessages.Announcement(summary).Should().Be("Added Magnet");
    }

    [Fact]
    public async Task AnUnreadableTorrentFile_IsRefusedWithoutAsking() {
        _service.OnReadTorrentFile = static _ => TorrentFileInfo.Invalid("bad.torrent isn't a valid torrent file.");
        var asked = false;
        var flow = new TorrentAdder(_service);

        var summary = await flow.AddAsync(Input(AddRequest.TorrentFile(@"C:\bad.torrent")), Folder, _ => {
            asked = true;
            return new AddChoice(Folder);
        });

        asked.Should().BeFalse();
        _service.AddCalls.Should().BeEmpty();
        summary.Refused.Select(static result => result.Reason).Should().Equal("bad.torrent isn't a valid torrent file.");
    }

    [Fact]
    public async Task AMagnetWithoutAName_IsCalledAMagnetLinkInThePrompt() {
        AddPrompt? asked = null;
        var flow = new TorrentAdder(_service);

        await flow.AddAsync(Input(AddRequest.Magnet(Debian)), Folder, prompt => {
            asked = prompt;
            return new AddChoice(Folder);
        });

        asked!.Name.Should().Be("Magnet link");
        asked.Count.Should().Be(1);
    }

    [Fact]
    public async Task TheInitialRequests_AreAddedOnce() {
        var flow = new TorrentAdder(_service, Input(1, AddRequest.Magnet(Ubuntu)));

        var first = await flow.AddInitialAsync(Folder);
        var second = await flow.AddInitialAsync(Folder);

        first.Added.Should().ContainSingle();
        first.Ignored.Should().Be(1);
        second.IsEmpty.Should().BeTrue();
        _service.AddCalls.Should().ContainSingle();
    }

    [Fact]
    public async Task NoInitialRequests_AddNothing() {
        var flow = new TorrentAdder(_service, ParsedInput.Empty);

        (await flow.AddInitialAsync(Folder)).IsEmpty.Should().BeTrue();
        _service.AddCalls.Should().BeEmpty();
    }
}
