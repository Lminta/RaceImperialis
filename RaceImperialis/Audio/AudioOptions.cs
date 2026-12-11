using System.ComponentModel.DataAnnotations;

namespace RaceImperialis.Audio;

public sealed class AudioOptions : IValidatableObject
{
    [Range(0d, 1d, ErrorMessage = "Master volume must be between 0% and 100%.")]
    public float MasterVolume { get; set; } = 1;

    [Range(0d, 1d, ErrorMessage = "Music volume must be between 0% and 100%.")]
    public float MusicVolume { get; set; } = .15f;

    [Range(0d, 1d, ErrorMessage = "Sound effects volume must be between 0% and 100%.")]
    public float SfxVolume { get; set; } = 1;

    public IEnumerable<ValidationResult> Validate(ValidationContext context)
    {
        if (!float.IsFinite(MasterVolume) || !float.IsFinite(MusicVolume) || !float.IsFinite(SfxVolume))
            yield return new("Audio volumes must be finite numbers.");
    }

    public static AudioOptions From(SoundSettings sound) => new()
    {
        MasterVolume = sound.Volume,
        MusicVolume = sound.MusicVolume,
        SfxVolume = sound.Sfx.Volume
    };

    public SoundSettings ApplyTo(SoundSettings baseSettings)
    {
        Validator.ValidateObject(this, new(this), validateAllProperties: true);
        var updated = baseSettings with
        {
            Volume = MasterVolume,
            MusicVolume = MusicVolume,
            Sfx = baseSettings.Sfx with { Volume = SfxVolume }
        };
        updated.Validate();
        return updated;
    }
}
