using Oire.Ondine.Services;

namespace Oire.Ondine.Tests.Ui;

/// <summary>An <see cref="ISoundPlayer"/> that records the sounds it was asked to play.</summary>
internal sealed class FakeSoundPlayer: ISoundPlayer {
    public List<SoundEvent> Played { get; } = [];

    public void Play(SoundEvent sound) => Played.Add(sound);
}
