using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace RaceImperialis.Audio;

public sealed class AudioPreferences(SoundSettings defaults, string path)
{
    private readonly SoundSettings _defaults = AudioOptions.From(defaults).ApplyTo(defaults);
    public SoundSettings Current { get; private set; } = AudioOptions.From(defaults).ApplyTo(defaults);
    public AudioOptions Defaults => AudioOptions.From(_defaults);

    public void Apply(AudioOptions options)
    {
        Current = options.ApplyTo(Current);
    }

    public async Task LoadAsync()
    {
        try
        {
            var json = File.Exists(path) ? await File.ReadAllTextAsync(path) : null;
            if (json == null) return;
            var saved = JsonSerializer.Deserialize<AudioOptions>(json, JsonSerializerOptions.Web);
            if (saved != null) Current = saved.ApplyTo(Current);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ValidationException or ArgumentException or InvalidDataException)
        {
            Console.WriteLine("[AUDIO] Saved preferences unavailable; using audio-settings.json.");
        }
    }

    public async Task SaveAsync()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(AudioOptions.From(Current), JsonSerializerOptions.Web));
        File.Move(temporary, path, overwrite: true);
    }
}
