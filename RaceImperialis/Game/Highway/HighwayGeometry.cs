using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

internal readonly record struct RoadSection(float StartCenter, float EndCenter, float StartHalfWidth, float EndHalfWidth)
{
    public RoadSection Reversed() => new(EndCenter, StartCenter, EndHalfWidth, StartHalfWidth);

    public RoadCrossSection Sample(float t)
    {
        // Match both tangent and curvature to the neighboring section at the seam.
        var blend = t * t * t * (t * (6 * t - 15) + 10);
        var shift = EndCenter - StartCenter;
        var guideShift = shift - (EndHalfWidth - StartHalfWidth);
        var slope = guideShift * 30 * t * t * (1 - t) * (1 - t) / SectionLength;
        return new(StartCenter + shift * blend, StartHalfWidth + (EndHalfWidth - StartHalfWidth) * blend,
            MathF.Sqrt(1 + slope * slope));
    }
}

internal static class HighwayGeometry
{
    internal const int ExitSlot = 8;
    internal const int SplitSlot = 9;
    internal const int SectionsPerGroup = 12;
    private const int EntrySlot = 11;
    private const float RoadCenter = WindowWidth / 2f;
    private const float OpposingHalfWidth = LaneWidth;
    private const float RampHalfWidth = LaneWidth / 2f;
    private const float NarrowHalfWidth = LaneWidth;
    private const float StandardHalfWidth = 3 * LaneWidth / 2;
    private const float WideHalfWidth = MaxLanes * LaneWidth / 2;
    private const float OuterShoulder = WallClearance + 1f / CarSettings.MetersPerBlock;
    private const float PillarClearance = .12f;

    // Between group seams, the median widens to a barrier, a divided stretch, or space for both ramps.
    private static readonly float[] MedianWidths = [0, 4, 4, 4, 9, 9, 0, 0, 4, 26, 26, 26, 0];

    internal static (int Left, int Right) RoadTiles(RoadCrossSection? road) => road is { } band
        ? (EdgeTile(band.Center - band.HalfWidth - WallClearance), EdgeTile(band.Center + band.HalfWidth + WallClearance))
        : (WindowWidth, -1);

    internal static (int Left, int Right) OuterShoulders(RoadCrossSection road, RoadCrossSection opposing)
    {
        var left = Math.Min(EdgeTile(opposing.LeftEdge - OuterShoulder),
            (int)MathF.Floor(opposing.LeftEdge - PillarClearance) - 1);
        var right = Math.Max(EdgeTile(road.RightEdge + OuterShoulder),
            (int)MathF.Ceiling(road.RightEdge + PillarClearance));
        return (left, right);
    }

    private static int EdgeTile(float x) => (int)MathF.Round(x - .5f);

    internal static RoadSection GetRoadSection(int seed, long section)
    {
        const float center = RoadCenter;
        if (section < 0) return GetRoadSection(seed, -section).Reversed();
        if (section == 0 || SlotAt(section) >= ExitSlot)
            return new(center, center, StandardHalfWidth, StandardHalfWidth);

        var group = (section - 1) / SectionsPerGroup;
        var choice = Mix(seed, ~group);
        var district = HighwayDistricts.At(section);
        var baseShift = district == HighwayDistrict.Agricultural ? 5 : 22;
        var shift = baseShift + 3 * (int)((choice >> 1) % 3);
        var side = center + ((choice & 1) == 0 ? shift : -shift);
        var sideWidth = district == HighwayDistrict.Agricultural ? WideHalfWidth : NarrowHalfWidth;
        var returnWidth = district == HighwayDistrict.Industrial ? NarrowHalfWidth : WideHalfWidth;
        return SlotAt(section) switch
        {
            0 => FromGuide(center, side, StandardHalfWidth, StandardHalfWidth),
            1 => FromGuide(side, side, StandardHalfWidth, StandardHalfWidth),
            2 => FromGuide(side, side, StandardHalfWidth, sideWidth),
            3 => FromGuide(side, side, sideWidth, sideWidth),
            4 => FromGuide(side, center, sideWidth, sideWidth),
            5 => FromGuide(center, center, sideWidth, returnWidth),
            6 => FromGuide(center, center, returnWidth, returnWidth),
            _ => FromGuide(center, center, returnWidth, StandardHalfWidth)
        };

        // Grow or shrink the paved shoulder on the right without moving the existing lanes.
        static RoadSection FromGuide(float start, float end, float startWidth, float endWidth) =>
            new(start + startWidth - StandardHalfWidth, end + endWidth - StandardHalfWidth, startWidth, endWidth);
    }

    internal static long SlotAt(long section) => (section - 1) % SectionsPerGroup;

    internal static RoadSection? GetRampSection(int seed, long section)
    {
        if (section < 0) return GetRampSection(seed, -section)?.Reversed();
        if (section == 0 || SlotAt(section) < ExitSlot) return null;
        var group = (section - 1) / SectionsPerGroup;
        var side = (Mix(seed, group) & 1) == 0 ? 1 : -1;
        var merge = RoadCenter + side * (StandardHalfWidth - RampHalfWidth);
        var split = RoadCenter + side * 17;
        var outer = RoadCenter + side * 24;
        return SlotAt(section) switch
        {
            ExitSlot => new(merge, split, RampHalfWidth, RampHalfWidth),
            SplitSlot => new(split, outer, RampHalfWidth, RampHalfWidth),
            EntrySlot => new(split, merge, RampHalfWidth, RampHalfWidth),
            _ => new(outer, split, RampHalfWidth, RampHalfWidth)
        };
    }

    internal static RoadSection GetOpposingSection(int seed, long section)
    {
        if (section < 0) return GetOpposingSection(seed, -section).Reversed();
        var main = GetRoadSection(seed, section);
        var slot = section == 0 ? 0 : (int)SlotAt(section);
        var startGap = section == 0 ? 0 : MedianWidths[slot];
        var endGap = section == 0 ? 0 : MedianWidths[slot + 1];
        return new(main.StartCenter - main.StartHalfWidth - OpposingHalfWidth - startGap,
            main.EndCenter - main.EndHalfWidth - OpposingHalfWidth - endGap,
            OpposingHalfWidth, OpposingHalfWidth);
    }

    internal static RoadSection? GetOpposingRampSection(int seed, long section)
    {
        if (section < 0) return GetOpposingRampSection(seed, -section)?.Reversed();
        if (section == 0 || SlotAt(section) < ExitSlot) return null;
        var road = GetOpposingSection(seed, section);
        var (start, end) = SlotAt(section) switch
        {
            ExitSlot => (RampHalfWidth, 6f),
            SplitSlot => (6f, 10f),
            EntrySlot => (6f, RampHalfWidth),
            _ => (10f, 6f)
        };
        return new(road.StartCenter - start, road.EndCenter - end, RampHalfWidth, RampHalfWidth);
    }

    internal static (int Lane, int Row, int ObjectId)? GetObstacle(int seed, long section, SectionScenery scenery, RoadSection geometry)
    {
        if (section < 0) return null;
        var choice = Mix(seed, ~section);
        if (section == 0)
            return ((choice & 1) == 0 ? -1 : 1, 38 + (int)(choice % 5), Barricade);

        // Use established lanes on straights, with space to see and pass each blockage.
        var slot = SlotAt(section);
        if (slot is not (1 or 3 or 6) || slot == 1 && section != 2 && (choice & 4) == 0) return null;
        var crate = section == 2 || (choice & 8) != 0;
        var obstacleRow = 22 + (int)((choice >> 8) % 5);
        var objectId = scenery.IsCovered(obstacleRow)
            ? (scenery.Style == TunnelStyle.Mountain
                ? (crate ? TunnelRoadCrate : TunnelBarricade)
                : (crate ? UnderpassRoadCrate : UnderpassBarricade))
            : (crate ? RoadCrate : Barricade);
        var road = geometry.Sample(.5f);
        var firstLane = (int)(choice % (uint)road.LaneCount);
        for (var index = 0; index < road.LaneCount; index++)
        {
            var laneIndex = (firstLane + index) % road.LaneCount;
            var lane = FirstLane + laneIndex;
            var cell = MathF.Floor(road.LaneCenter(lane));
            // A grid-cell obstacle is 3 m wide. Keep neighboring lanes passable by a car.
            const float carClearance = 1.05f / CarSettings.MetersPerBlock;
            if (laneIndex > 0 && cell - road.LaneCenter(lane - 1) < carClearance ||
                laneIndex + 1 < road.LaneCount && road.LaneCenter(lane + 1) - (cell + 1) < carClearance)
                continue;
            return (lane, obstacleRow, objectId);
        }
        return null;
    }

    // Use integer mixing so the same seed and section work across processes and runtimes.
    internal static ulong Mix(int seed, long section)
    {
        unchecked
        {
            var value = (ulong)section + 0x9e3779b97f4a7c15UL * ((ulong)(uint)seed + 1);
            value = (value ^ (value >> 30)) * 0xbf58476d1ce4e5b9UL;
            value = (value ^ (value >> 27)) * 0x94d049bb133111ebUL;
            return value ^ (value >> 31);
        }
    }
}
