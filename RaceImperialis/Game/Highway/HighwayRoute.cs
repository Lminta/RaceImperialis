using System.Numerics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayGeometry;

namespace RaceImperialis.Game;

internal enum SceneryKind { Boulevard, Tunnel, Industrial, OpenCountry }

internal readonly record struct TransitionTunnel(long FirstSection)
{
    public long EndSection => FirstSection + SectionsPerWindow;
    public bool Contains(long section) => section >= FirstSection && section < EndSection;
}

internal readonly record struct SectionScenery(SceneryKind Kind, TunnelStyle Style, TransitionTunnel? Transition = null)
{
    public bool IsDecorRow(int row) => Style == TunnelStyle.Bridge ? row is 8 or 13 or 32 or 37 : row % 6 == 3;

    public bool IsCovered(int row) => Kind == SceneryKind.Tunnel &&
        (Style != TunnelStyle.Bridge || row is (>= 6 and <= 15) or (>= 30 and <= 39));

    public bool IsPortal(long section, int row)
    {
        if (Transition is { } tunnel)
            return row == 0 && section == tunnel.FirstSection ||
                   row == SectionLength - 1 && section == tunnel.EndSection - 1;
        return Kind == SceneryKind.Tunnel && (Style == TunnelStyle.Bridge
            ? row is 6 or 15 or 30 or 39
            : row == 0 || row == SectionLength - 1);
    }
}

internal readonly record struct HighwaySection(
    long Number, int Seed, RoadSection Road, RoadSection? Ramp, RoadSection Opposing, RoadSection? OpposingRamp,
    SectionScenery Scenery)
{
    public HighwayDistrict Environment => HighwayDistricts.At(Number);
    public ulong Decoration { get; } = Mix(Seed, Number);
    public bool HasArch => Ramp == null && Scenery.Kind == SceneryKind.Boulevard &&
        (Number == 0 || (Decoration & 1) == 0);
    public int ArchFrontRow => Number == 0 ? 44 : 19;
    public bool IsArchRow(int row) => HasArch && row - ArchFrontRow is 0 or 1;
    public (int Lane, int Row, int ObjectId)? Obstacle { get; } = GetObstacle(Seed, Number, Scenery, Road);
}

internal sealed class HighwayRoute(int initialSeed)
{
    private readonly Dictionary<long, int> _groupSeeds = [];
    private readonly List<TransitionTunnel> _transitionTunnels = [];
    private long _firstRetainedGroup;
    private int _forwardSeed = initialSeed;
    private int _backwardSeed = initialSeed;

    public HighwaySection GetSection(long section)
    {
        var seed = SeedForGroup(GroupAt(section));
        return new(section, seed, GetRoadSection(seed, section), GetRampSection(seed, section),
            GetOpposingSection(seed, section), GetOpposingRampSection(seed, section), SceneryAt(seed, section));
    }

    public void RetainWindow(long firstSection, long shift)
    {
        var endSection = firstSection + SectionsPerWindow;
        var firstGroup = GroupAt(firstSection);
        var lastGroup = GroupAt(endSection - 1);
        for (var group = firstGroup; group <= lastGroup; group++)
            _groupSeeds.TryAdd(group, SeedForGroup(group));

        // Keep whole groups at each end, so a fresh continuation joins at a fixed road seam.
        // Each discarded group changes only the seed on the side we left behind.
        foreach (var group in _groupSeeds.Keys.Order().ToArray())
        {
            if (group >= firstGroup && group <= lastGroup) continue;
            ref var continuation = ref (group < firstGroup ? ref _backwardSeed : ref _forwardSeed);
            continuation = ChangeSeed(continuation, group);
            _groupSeeds.Remove(group);
        }
        _firstRetainedGroup = firstGroup;

        // A tunnel remains intact while any of it is in the window or is still ahead.
        _transitionTunnels.RemoveAll(tunnel => shift > 0 && tunnel.EndSection <= firstSection ||
            shift < 0 && tunnel.FirstSection >= endSection);
    }

    private static long GroupAt(long section) => section == 0
        ? 0 : Math.Sign(section) * ((Math.Abs(section) - 1) / SectionsPerGroup + 1);

    private int SeedForGroup(long group) => _groupSeeds.TryGetValue(group, out var seed)
        ? seed : group < _firstRetainedGroup ? _backwardSeed : _forwardSeed;

    private static int ChangeSeed(int seed, long choice) => seed ^ unchecked((int)(Mix(seed, choice) | 1));

    private SectionScenery SceneryAt(int seed, long section)
    {
        foreach (var tunnel in _transitionTunnels)
            if (tunnel.Contains(section)) return new(SceneryKind.Tunnel, TunnelStyle.Mountain, tunnel);

        if (HighwayDistricts.HasSkyConnector(section)) return new(SceneryKind.Tunnel, TunnelStyle.Building);

        var kind = GetScenery(seed, section);
        return new(kind, kind == SceneryKind.Tunnel ? GetTunnelStyle(seed, section) : default);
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
        if (section == 0) return;

        var group = GroupAt(section);
        var direction = Math.Sign(windowShift);
        var splitSlot = Math.Sign(section) == direction ? SplitSlot : SplitSlot + 1;
        if (SlotAt(Math.Abs(section)) != splitSlot || _groupSeeds.ContainsKey(group + direction)) return;

        var seed = SeedForGroup(group);
        var fraction = position.Y / SectionLength - localSection;
        var ramp = GetRampSection(seed, section)!.Value.Sample(fraction);
        var opposingRamp = GetOpposingRampSection(seed, section)!.Value.Sample(fraction);
        var takeForwardRamp = MathF.Abs(position.X - ramp.Center) <= ramp.HalfWidth + WallClearance;
        var takeOpposingRamp = MathF.Abs(position.X - opposingRamp.Center) <= opposingRamp.HalfWidth + WallClearance;
        if (!takeForwardRamp && !takeOpposingRamp) return;

        // Keep the junction stable and choose the next group beyond the visible road.
        ref var continuation = ref (direction < 0 ? ref _backwardSeed : ref _forwardSeed);
        continuation = ChangeSeed(continuation, takeOpposingRamp ? ~section : section);
    }

    private static SceneryKind GetScenery(int seed, long section)
    {
        var district = HighwayDistricts.At(section);
        if (district == HighwayDistrict.Agricultural) return SceneryKind.OpenCountry;

        var distance = Math.Abs(section);
        var slot = distance % 3;
        if (slot == 0 || SlotAt(distance) >= ExitSlot)
            return district == HighwayDistrict.Industrial ? SceneryKind.Industrial : SceneryKind.Boulevard;
        var tunnelSlot = (Mix(seed, section / 3) & 1) == 0 ? 1 : 2;
        return slot == tunnelSlot ? SceneryKind.Tunnel : SceneryKind.Industrial;
    }

    private static TunnelStyle GetTunnelStyle(int seed, long section)
    {
        // Each 12-section cycle contains 3 tunnel sections (3-section groups 0, 1, 2 mod 4).
        // Permute the 3 archetypes per seed and cycle so every drive showcases buildings, bridges, and mountains.
        var group = Math.Abs(section) / 3;
        var cycle = group / 4;
        var indexInCycle = (int)(((group % 4) + 4) % 4);
        var start = (int)(Mix(seed, cycle ^ 0x517cc1b7L) % 3);
        return (TunnelStyle)((start + indexInCycle) % 3);
    }
}
