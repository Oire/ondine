using System.Buffers.Binary;
using System.Text;
using AwesomeAssertions;
using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Services;

/// <summary>
/// Every background event has its sound next to the exe: a 16-bit PCM WAV under a second, credited in
/// THIRD-PARTY-NOTICES.txt. And <see cref="SoundPlayer"/> stays quiet about a missing one.
/// </summary>
public sealed class SoundFilesTests {
    /// <summary>Every background event, by number: <see cref="SoundEvent"/> is internal.</summary>
    public static TheoryData<int> Events => [.. Enum.GetValues<SoundEvent>().Select(static kind => (int)kind)];

    [Theory]
    [MemberData(nameof(Events))]
    public void EveryEvent_HasAShortPcmWave_InTheOutputFolder(int kind) {
        var path = new SoundPlayer().PathOf((SoundEvent)kind);
        File.Exists(path).Should().BeTrue($"the build copies {Path.GetFileName(path)} next to ondine.exe");

        var bytes = File.ReadAllBytes(path);
        Encoding.ASCII.GetString(bytes, 0, 4).Should().Be("RIFF");
        Encoding.ASCII.GetString(bytes, 8, 4).Should().Be("WAVE");
        BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4)).Should().Be((uint)bytes.Length - 8);

        var format = Chunk(bytes, "fmt ");
        BinaryPrimitives.ReadUInt16LittleEndian(format).Should().Be(1, "PlaySound plays plain PCM");
        var channels = BinaryPrimitives.ReadUInt16LittleEndian(format[2..]);
        var sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(format[4..]);
        var bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(format[14..]);
        bitsPerSample.Should().Be(16);

        var seconds = Chunk(bytes, "data").Length / (double)(sampleRate * channels * (bitsPerSample / 8));
        seconds.Should().BeInRange(0.05, 1, "a background event's sound is short");
    }

    [Theory]
    [MemberData(nameof(Events))]
    public void EverySound_IsCredited(int kind) {
        var notices = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"));
        var file = SoundPlayer.FileName((SoundEvent)kind);

        notices.Split('\n').Should().ContainSingle(line => line.StartsWith(@"- sounds\" + file + ": ", StringComparison.Ordinal)
            && line.Contains(".ogg from ", StringComparison.Ordinal));
        notices.Should().Contain("CC0").And.Contain("https://kenney.nl/assets/interface-sounds");
    }

    [Fact]
    public void TheFileNames_AreTheEventsNames() {
        Enum.GetValues<SoundEvent>().Select(SoundPlayer.FileName)
            .Should().Equal("finished.wav", "vpn-lost.wav", "vpn-back.wav", "error.wav", "metered.wav");
    }

    [Fact]
    public void AMissingSound_PlaysNothing_WithoutThrowing() {
        var folder = Path.Combine(Path.GetTempPath(), "Ondine.Tests", Guid.NewGuid().ToString("N"));
        var player = new SoundPlayer(folder);

        var playing = () => {
            player.Play(SoundEvent.Finished);
            player.Play(SoundEvent.Finished);
        };

        playing.Should().NotThrow();
        player.PathOf(SoundEvent.VpnLost).Should().Be(Path.Combine(folder, "vpn-lost.wav"));
    }

    /// <summary>The contents of the first chunk with <paramref name="id"/> in a RIFF file.</summary>
    private static ReadOnlySpan<byte> Chunk(byte[] riff, string id) {
        for (var offset = 12; offset + 8 <= riff.Length;) {
            var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(riff.AsSpan(offset + 4));
            if (Encoding.ASCII.GetString(riff, offset, 4) == id) {
                return riff.AsSpan(offset + 8, size);
            }

            // Chunks are padded to an even length.
            offset += 8 + size + (size % 2);
        }

        throw new InvalidDataException($"The file has no \"{id}\" chunk.");
    }
}
