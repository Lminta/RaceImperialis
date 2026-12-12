namespace RaceImperialis.Audio;

/// <summary>Stable engine timbres per car, randomized transient sounds.</summary>
public sealed class SfxVariantSelector(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private readonly Dictionary<SfxCue, int> _previous = [];

    public int Select(SfxCue cue, int count, int emitterId = 0)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        // Matching idle/load list indices give each car its own stable pair,
        // including when a voice is recreated after leaving hearing range.
        if (cue is SfxCue.EngineIdle or SfxCue.EngineLoad)
            return (int)(Math.Abs((long)emitterId) % count);
        var index = NextVariant(_random, count, _previous.GetValueOrDefault(cue, -1));
        _previous[cue] = index;
        return index;
    }

    internal static int NextVariant(Random random, int count, int previous)
    {
        if (count == 1) return 0;
        if (previous < 0 || previous >= count) return random.Next(count);
        var index = random.Next(count - 1);
        return index < previous ? index : index + 1;
    }
}
