using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayGeometry;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

/// <summary>The section geometry and collision tiles for one streamed window.</summary>
internal sealed class HighwayWindow
{
    public long FirstSection { get; }
    // Include the next section's first sample so markings interpolate through the last row.
    public HighwaySection[] Sections { get; }
    public int[][] Tiles { get; }
    public (int Left, int Right)[] RoadsideBounds { get; }
    public BuildingColumn[] RoadsideBuildings { get; }
    public ParkedCivilian[] ParkedCars { get; }

    public HighwayWindow(HighwayRoute route, long firstSection)
    {
        FirstSection = firstSection;
        Sections = new HighwaySection[SectionsPerWindow + 1];
        for (var index = 0; index < Sections.Length; index++)
            Sections[index] = route.GetSection(firstSection + index);
        RoadsideBounds = new (int Left, int Right)[WindowLength];
        Tiles = BuildTiles(Sections, RoadsideBounds);
        (RoadsideBuildings, ParkedCars) = HighwayDistrictBuildings.Place(Sections, Tiles, RoadsideBounds);
    }

    private static int[][] BuildTiles(HighwaySection[] sections, (int Left, int Right)[] roadsideBounds)
    {
        var cells = new int[WindowWidth][];
        for (var x = 0; x < WindowWidth; x++) cells[x] = new int[WindowLength];

        for (var index = 0; index < SectionsPerWindow; index++)
        {
            var profile = sections[index];
            var offset = index * SectionLength;
            var section = profile.Number;
            var scenery = profile.Scenery;
            var environment = profile.Environment;
            var (district, tunnelStyle, _) = scenery;
            var obstacle = profile.Obstacle;
            var decoration = profile.Decoration;
            var hasArch = profile.HasArch;
            var archFrontRow = profile.ArchFrontRow;
            var lanternOffset = (int)(decoration % 3);
            var landmarkRow = 24 + (int)((decoration >> 4) % 8);
            var secondaryRow = 12 + (int)((decoration >> 10) % 8);
            var landmarkSide = (decoration & 8) == 0 ? -1 : 1;
            var shrineSide = section == 0 ? -1 : ((decoration & 16) == 0 ? -1 : 1);
            var airshipRow = section == 0 ? 34 : 22;
            var airshipSide = section == 0 ? -1 : ((decoration & 32) == 0 ? -1 : 1);
            var boulevardMonument = (int)((decoration >> 6) % 3);
            for (var row = 0; row < SectionLength; row++)
            {
                var y = offset + row;
                var end = y == 0 || y == WindowLength - 1;
                var fraction = (row + .5f) / SectionLength;
                var road = profile.Road.Sample(fraction);
                var ramp = profile.Ramp?.Sample(fraction);
                var opposing = profile.Opposing.Sample(fraction);
                var opposingRamp = profile.OpposingRamp?.Sample(fraction);
                // The coarse wall grid needs a shoulder between its steps and the painted road edge.
                var (left, right) = RoadTiles(road);
                var (rampLeft, rampRight) = RoadTiles(ramp);
                var (opposingLeft, opposingRight) = RoadTiles(opposing);
                var (opposingRampLeft, opposingRampRight) = RoadTiles(opposingRamp);
                var outerRight = road.RightEdge;
                var outerLeft = opposing.LeftEdge;
                if (ramp == null)
                {
                    // Reserve a full shoulder cell for props outside the interchange.
                    (opposingLeft, right) = OuterShoulders(road, opposing);
                }
                var roadsideLeft = Math.Min(opposingLeft, Math.Min(rampLeft, opposingRampLeft));
                var roadsideRight = Math.Max(right, Math.Max(rampRight, opposingRampRight));
                roadsideBounds[y] = (roadsideLeft, roadsideRight);
                var landmarkX = landmarkSide < 0 ? opposingLeft - 5 : right + 5;
                var oppositeLandmarkX = landmarkSide < 0 ? right + 5 : opposingLeft - 5;
                var smokestackX = landmarkSide < 0 ? right + 6 : opposingLeft - 6;
                var shrineX = shrineSide < 0 ? opposingLeft - 2 : right + 2;
                var airshipX = airshipSide < 0 ? opposingLeft - 10 : right + 10;
                var mainEdge = road.LeftEdge;
                var opposingEdge = opposing.RightEdge;
                var medianWidth = mainEdge - opposingEdge;
                var medianTile = (int)MathF.Floor((mainEdge + opposingEdge) / 2);
                var covered = scenery.IsCovered(row);
                var isArch = profile.IsArchRow(row);
                var structureWidth = HighwayStructures.RoadsideWidth(environment, tunnelStyle, covered, isArch);
                var elevated = covered && tunnelStyle != TunnelStyle.Mountain;
                var roadId = covered ? (elevated ? UnderpassRoad : TunnelRoad) : isArch ? UnderpassRoad : Road;
                var shoulderId = covered ? (elevated ? UnderpassShoulder : TunnelShoulder) : isArch ? UnderpassShoulder : Shoulder;
                var pillar = district == SceneryKind.Boulevard && row is 10 or 34 ? Obelisk
                    : row % 12 == 3 + lanternOffset ? Lantern : 0;
                var portal = scenery.IsPortal(section, row);
                var wall = covered ? (portal ? PortalWall : TunnelWall)
                    : isArch ? PortalWall
                    : district == SceneryKind.Industrial ? IndustrialWall : StoneWall;
                var isCurve = !covered && !isArch && ramp == null && MathF.Abs(profile.Road.EndCenter - profile.Road.StartCenter) > 4f;
                var curveRight = profile.Road.EndCenter > profile.Road.StartCenter;
                var isBrazierRow = hasArch && (section == 0 ? row == 43 : row is 18 or 21) ||
                    district == SceneryKind.Tunnel && tunnelStyle == TunnelStyle.Bridge && row is 4 or 17 or 28 or 41;
                var isChevronRow = isCurve && row is 8 or 16 or 24 or 32 or 40;
                for (var x = 0; x < WindowWidth; x++)
                {
                    var highwayEdge = x == left || x == right;
                    var onHighway = x >= left && x <= right;
                    var onOpposing = x >= opposingLeft && x <= opposingRight;
                    var onRamp = x >= rampLeft && x <= rampRight;
                    var onOpposingRamp = x >= opposingRampLeft && x <= opposingRampRight;
                    if (!end && medianWidth <= PaintedMedianLimit && x > opposingRight && x < left)
                    {
                        cells[x][y] = roadId;
                        continue;
                    }
                    if (!end && !onRamp && !onOpposingRamp && x == medianTile && medianWidth is > PaintedMedianLimit and < 6)
                    {
                        cells[x][y] = covered || isArch ? wall : MedianBarrier;
                        continue;
                    }
                    if (!end && ramp == null && (x == right || x == opposingLeft))
                    {
                        if (isArch && row == archFrontRow)
                        {
                            cells[x][y] = ArchBanner;
                            continue;
                        }
                        if (covered && !portal && scenery.IsDecorRow(row))
                        {
                            cells[x][y] = x == right
                                ? (elevated ? UnderpassDecorRight : TunnelDecorRight)
                                : (elevated ? UnderpassDecorLeft : TunnelDecorLeft);
                            continue;
                        }
                        if (!covered && !isArch)
                        {
                            if (district == SceneryKind.Boulevard && row == 21 && x == right)
                            {
                                cells[x][y] = TollKiosk;
                                continue;
                            }
                            if (district is SceneryKind.Boulevard or SceneryKind.Industrial && row == 31)
                            {
                                cells[x][y] = TimingPylon;
                                continue;
                            }
                            if (pillar != 0)
                            {
                                cells[x][y] = pillar;
                                continue;
                            }
                            if (isBrazierRow)
                            {
                                cells[x][y] = Brazier;
                                continue;
                            }
                            if (isChevronRow && (curveRight ? x == opposingLeft : x == right))
                            {
                                cells[x][y] = curveRight ? ChevronRight : ChevronLeft;
                                continue;
                            }
                        }
                    }
                    if (!end && (onRamp || onOpposingRamp || onOpposing && (!onHighway || highwayEdge)))
                    {
                        var outsideEdge = x == opposingLeft || onOpposing && x + .5f <= outerLeft || x == opposingRight && !onHighway ||
                            !onHighway && (x == rampLeft || x == rampRight || x == opposingRampLeft || x == opposingRampRight);
                        cells[x][y] = outsideEdge ? shoulderId : roadId;
                        continue;
                    }
                    if (!end && ramp == null && !covered && !isArch && x > 1 && x < WindowWidth - 2 &&
                        (x < opposingLeft - 1 || x > right + 1))
                    {
                        if (district == SceneryKind.Boulevard && row == 26 && x == shrineX)
                        {
                            cells[x][y] = RoadsideShrine;
                            continue;
                        }
                        if (district is SceneryKind.Boulevard or SceneryKind.Industrial &&
                            row is 6 or 18 or 30 or 42 && (x == opposingLeft - 2 || x == right + 2))
                        {
                            cells[x][y] = BannerImperial;
                            continue;
                        }
                        if (district == SceneryKind.Boulevard)
                        {
                            if (section == 0)
                            {
                                if (row == 28 && x == opposingLeft - 5)
                                {
                                    cells[x][y] = StatueSaint;
                                    continue;
                                }
                                if (row == 36 && x == right + 5)
                                {
                                    cells[x][y] = StatueEmperor;
                                    continue;
                                }
                            }
                            else
                            {
                                if (row == landmarkRow && x == landmarkX)
                                {
                                    cells[x][y] = boulevardMonument switch
                                    {
                                        0 => StatueEmperor,
                                        1 => StatueSaint,
                                        _ => Spire
                                    };
                                    continue;
                                }
                                if (row == secondaryRow && x == oppositeLandmarkX)
                                {
                                    cells[x][y] = boulevardMonument switch
                                    {
                                        0 => StatueSaint,
                                        1 => Spire,
                                        _ => StatueEmperor
                                    };
                                    continue;
                                }
                            }
                        }
                        else if (district == SceneryKind.Industrial)
                        {
                            if (row == landmarkRow && x == landmarkX)
                            {
                                cells[x][y] = Bastion;
                                continue;
                            }
                            if (row is 16 or 38 && x == smokestackX)
                            {
                                cells[x][y] = Smokestack;
                                continue;
                            }
                        }
                        if (district is SceneryKind.Boulevard or SceneryKind.Industrial &&
                            (section == 0 || (decoration & 3) == 0) &&
                            row == airshipRow && x == airshipX && x > 2 && x < WindowWidth - 3)
                        {
                            cells[x][y] = Airship;
                            continue;
                        }
                    }
                    if (!end && x > 0 && x < WindowWidth - 1 &&
                        (x < roadsideLeft || x > roadsideRight))
                    {
                        var outsideRight = x > roadsideRight;
                        var distance = outsideRight ? x - roadsideRight : roadsideLeft - x;
                        if (distance > structureWidth)
                        {
                            cells[x][y] = HighwayDistricts.RoadsideTile(environment, row, distance, outsideRight);
                            continue;
                        }
                    }
                    if (end || x < left || x > right)
                    {
                        var median = x > opposingRight && x < left && left - opposingRight <= 6;
                        cells[x][y] = !end && median && !covered && !isArch ? MedianBarrier : wall;
                        continue;
                    }

                    var shoulder = highwayEdge || x + .5f >= outerRight;
                    cells[x][y] = shoulder switch
                    {
                        true => shoulderId,
                        _ when obstacle is { } block && row == block.Row &&
                            x == (int)MathF.Floor(road.LaneCenter(block.Lane)) => block.ObjectId,
                        _ => roadId
                    };
                }
            }
        }
        return cells;
    }
}
