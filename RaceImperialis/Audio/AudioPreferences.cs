namespace RaceImperialis.Audio;

public sealed class AudioPreferences(SoundSettings defaults, string path)
{
    private readonly PreferenceFile _file = new(path, "AUDIO");
    private readonly SoundSettings _defaults = AudioOptions.From(defaults).ApplyTo(defaults);

    public SoundSettings Current { get; private set; } = AudioOptions.From(defaults).ApplyTo(defaults);
    public AudioOptions Defaults => AudioOptions.From(_defaults);

    public void Apply(AudioOptions options)
    {
        Current = options.ApplyTo(Current);
    }

    public Task LoadAsync() => _file.LoadAsync(Defaults, Apply);

    public Task SaveAsync() => _file.SaveAsync(AudioOptions.From(Current));

    internal async Task SaveAndApplyAsync(SoundSettings next)
    {
        await _file.SaveAsync(AudioOptions.From(next)).ConfigureAwait(false);
        Current = next;
    }
}
