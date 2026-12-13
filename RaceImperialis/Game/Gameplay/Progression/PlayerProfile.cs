using System.Text.Json;

namespace RaceImperialis.Game;

internal sealed record PlayerProfile
{
    public int Version { get; init; } = 1;
    public long Reputation { get; init; }
    public long Money { get; init; }
    public long CompletedRuns { get; init; }
    public long Absolutions { get; init; }

    public PlayerProfile Apply(RunResult result) => this with
    {
        Reputation = Reputation + result.BankedReputation,
        Money = Money + result.BankedMoney,
        CompletedRuns = CompletedRuns + (result.Outcome == RunOutcome.Completed ? 1 : 0),
        Absolutions = Absolutions + result.Absolutions
    };
}

/// <summary>A null path keeps smoke scenarios entirely in memory.</summary>
internal sealed class ProfileStore(string? path)
{
    public PlayerProfile Current { get; private set; } = new();
    public string? Warning { get; private set; }
    private bool _readOnly;

    public void Load()
    {
        if (path == null) return;
        try
        {
            using var stream = File.OpenRead(path);
            var profile = JsonSerializer.Deserialize<PlayerProfile>(stream, JsonSerializerOptions.Web);
            if (profile == null || profile.Version != 1 || profile.Money < 0 || profile.Reputation < 0 ||
                profile.CompletedRuns < 0 || profile.Absolutions < 0)
                throw new InvalidDataException("Invalid or unsupported profile.");
            Current = profile;
        }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            // Don't overwrite unreadable data or a newer game's save.
            _readOnly = true;
            Warning = "Profile unavailable. Progress is temporary.";
            Console.Error.WriteLine($"[PROFILE] {e.Message}");
        }
    }

    public void Bank(RunResult result)
    {
        Current = Current.Apply(result);
        if (path == null || _readOnly) return;
        try
        {
            new PreferenceFile(path, "PROFILE").SaveAsync(Current).GetAwaiter().GetResult();
            Warning = null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Warning = "Could not save. Progress is in memory.";
            Console.Error.WriteLine($"[PROFILE] {e.Message}");
        }
    }
}
