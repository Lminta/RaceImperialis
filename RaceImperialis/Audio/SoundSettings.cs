namespace RaceImperialis.Audio;

public sealed record SoundSettings : MusicSettings
{
    public SfxSettings Sfx { get; init; } = new();

    public override void Validate()
    {
        base.Validate();
        static bool ValidVolume(float value) => float.IsFinite(value) && value >= 0 && value <= 1;
        if (!ValidVolume(Volume) || !ValidVolume(MusicVolume) ||
            !float.IsFinite(MusicCrossfadeSeconds) || MusicCrossfadeSeconds < 0)
            throw new InvalidDataException("Sound volumes must be between zero and one; musicCrossfadeSeconds must be finite and nonnegative.");
        if (Sfx == null) throw new InvalidDataException("Audio settings need an SFX configuration.");
        Sfx.Validate();
    }
}
