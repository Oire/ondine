namespace Oire.Ondine.Services;

/// <summary>Plays Ondine's sound for a background event; what the notifier uses, and what tests fake.</summary>
internal interface ISoundPlayer {
    /// <summary>Starts the sound of <paramref name="sound"/> and returns at once.</summary>
    void Play(SoundEvent sound);
}
