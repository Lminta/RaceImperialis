using System.Numerics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayGeometry;

namespace RaceImperialis.Game;

internal enum District { Boulevard, Tunnel, Industrial }

internal readonly record struct TransitionTunnel(long FirstSection)
{
    public long EndSection => FirstSection + SectionsPerWindow;
    public bool Contains(long section) => section >= FirstSection && section < EndSection;
}

internal readonly record struct SectionScenery(District District, TunnelStyle Style, TransitionTunnel? Transition = null)
{
    public bool IsDecorRow(int row) => Style == TunnelStyle.Bridge ? row is 8 or 13 or 32 or 37 : row % 6 == 3;

    public bool IsCovered(int row) => District == District.Tunnel &&
        (Style != TunnelStyle.Bridge || row is (>= 6 and <= 15) or (>= 30 and <= 39));

    public bool IsPortal(long section, int row)
    {
        if (Transition is { } tunnel)
            return row == 0 && section == tunnel.FirstSection ||
                   row == SectionLength - 1 && section == tunnel.EndSection - 1;
        return District == District.Tunnel && (Style == TunnelStyle.Bridge
            ? row is 6 or 15 or 30 or 39
            : row == 0 || row == SectionLength - 1);
    }
}

internal readonly record struct HighwaySection(
    long Number, int Seed, RoadSection Road, RoadSection? Ramp, RoadSection Opposing, RoadSection? OpposingRamp,
    SectionScenery Scenery)
{
    public ulong Decoration { get; } = Mix(Seed, Number);
    public bool HasArch => Ramp == null && Scenery.District == District.Boulevard &&
        (Number == 0 || Number > 0 && (Decoration & 1) == 0);
    public int ArchFrontRow => Number == 0 ? 44 : 19;
    public bool IsArchRow(int row) => HasArch && row - ArchFrontRow is 0 or 1;
    public (int Lane, int Row, int ObjectId)? Obstacle { get; } = GetObstacle(Seed, Number, Scenery, Road);
}

internal sealed class HighwayRoute(int initialSeed)
{
    private readonly SortedList<long, int> _forwardSeeds = new() { [0] = initialSeed };
    private readonly SortedList<long, int> _backwardSeeds = new() { [0] = initialSeed };
    private readonly List<TransitionTunnel> _transitionTunnels = [];
    private long _lastForwardSplit;
    private long _lastBackwardSplit;

    public HighwaySection GetSection(long section)
    {
        var seed = SeedAt(section);
        return new(section, seed, GetRoadSection(seed, section), GetRampSection(seed, section),
            GetOpposingSection(seed, section), GetOpposingRampSection(seed, section), SceneryAt(seed, section));
    }

    private int SeedAt(long section)
    {
        var seeds = section < 0 ? _backwardSeeds : _forwardSeeds;
        var distance = Math.Abs(section);
        var low = 0;
        var high = seeds.Count;
        while (low + 1 < high)
        {
            var middle = low + (high - low) / 2;
            if (seeds.Keys[middle] <= distance) low = middle;
            else high = middle;
        }
        return seeds.Values[low];
    }

    private SectionScenery SceneryAt(int seed, long section)
    {
        foreach (var tunnel in _transitionTunnels)
            if (tunnel.Contains(section)) return new(District.Tunnel, TunnelStyle.Mountain, tunnel);

        var district = GetDistrict(seed, section);
        return new(district, district == District.Tunnel ? GetTunnelStyle(seed, section) : default);
    }

    public TransitionTunnel ReserveTransitionTunnel(long firstWindowSection, int direction, TransitionTunnel? previous)
    {
        // Reuse a tunnel already built in this direction when the player turns back toward it.
        TransitionTunnel? nearest = null;
        foreach (var tunnel in _transitionTunnels)
        {
            if (tunnel == previous || tunnel.FirstSection.CompareTo(firstWindowSection) != direction) continue;
            if (nearest == null || tunnel.FirstSection.CompareTo(nearest.Value.FirstSection) == -direction)
                nearest = tunnel;
        }
        if (nearest is { } existing) return existing;

        // Only change scenery outside the loaded window, and leave interchanges intact.
        var next = firstWindowSection + direction * SectionsPerWindow;
        for (var start = next; ; start += direction)
        {
            if (!Enumerable.Range(0, SectionsPerWindow).All(offset =>
            {
                var section = start + offset;
                return section != 0 && SlotAt(Math.Abs(section)) < ExitSlot &&
                    !_transitionTunnels.Exists(tunnel => tunnel.Contains(section));
            })) continue;

            var tunnel = new TransitionTunnel(start);
            _transitionTunnels.Add(tunnel);
            return tunnel;
        }
    }

    public void ObserveChoice(Vector2 position, long firstSection, long windowShift)
    {
        var localSection = (long)MathF.Floor(position.Y / SectionLength);
        var section = firstSection + localSection;
        if (section == 0 || Math.Sign(section) != Math.Sign(windowShift)) return;

        var distance = Math.Abs(section);
        ref var lastSplit = ref (section < 0 ? ref _lastBackwardSplit : ref _lastForwardSplit);
        if (distance <= lastSplit || SlotAt(distance) != SplitSlot) return;

        lastSplit = distance;
        var seed = SeedAt(section);
        var fraction = position.Y / SectionLength - localSection;
        var ramp = GetRampSection(seed, section)!.Value.Sample(fraction);
        var opposingRamp = GetOpposingRampSection(seed, section)!.Value.Sample(fraction);
        var takeForwardRamp = MathF.Abs(position.X - ramp.Center) <= ramp.HalfWidth + WallClearance;
        var takeOpposingRamp = MathF.Abs(position.X - opposingRamp.Center) <= opposingRamp.HalfWidth + WallClearance;
        if (takeForwardRamp || takeOpposingRamp)
        {
            // Keep the junction stable and choose the next group beyond the visible road.
            var seeds = section < 0 ? _backwardSeeds : _forwardSeeds;
            var nextGroup = distance + SectionsPerGroup - SplitSlot;
            var choice = takeOpposingRamp ? ~section : section;
            seeds.Add(nextGroup, seed ^ unchecked((int)(Mix(seed, choice) | 1)));
        }
    }

    private static District GetDistrict(int seed, long section)
    {
        var slot = section % 3;
        if (section <= 0 || slot == 0 || SlotAt(section) >= ExitSlot) return District.Boulevard;
        var tunnelSlot = (Mix(seed, section / 3) & 1) == 0 ? 1 : 2;
        return slot == tunnelSlot ? District.Tunnel : District.Industrial;
    }

    private static TunnelStyle GetTunnelStyle(int seed, long section)
    {
        // Each 12-section cycle contains 3 tunnel sections (3-section groups 0, 1, 2 mod 4).
        // Permute the 3 archetypes per seed and cycle so every drive showcases buildings, bridges, and mountains.
        var group = section / 3;
        var cycle = group / 4;
        var indexInCycle = (int)(((group % 4) + 4) % 4);
        var start = (int)(Mix(seed, cycle ^ 0x517cc1b7L) % 3);
        return (TunnelStyle)((start + indexInCycle) % 3);
    }
}
