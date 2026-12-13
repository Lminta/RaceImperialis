using System.Numerics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

internal readonly record struct BuildingColumn(float Top, int Wall, float StoreyHeight);
internal readonly record struct ParkedCivilian(Vector2 Position, float Heading, CivilianModel Model, bool AlternatePaint);

internal static class HighwayDistrictBuildings
{
    private enum Roofline { Flat, Stepped, Gabled, Tower }
    private enum Entrance { Highway, FirstRow, LastRow }

    private readonly record struct Lot(int Row, int Frontage, int Depth, int Setback, int Floors, Roofline Roof,
        Entrance Door = Entrance.Highway);
    private readonly record struct Architecture(int Ground, int Wall, float StoreyHeight, int StreetDepth);

    public static (BuildingColumn[] Buildings, ParkedCivilian[] ParkedCars) Place(
        HighwaySection[] sections, int[][] tiles, (int Left, int Right)[] roadsideBounds)
    {
        var buildings = new BuildingColumn[WindowWidth * WindowLength];
        var parkedCars = new List<ParkedCivilian>();
        for (var index = 0; index < SectionsPerWindow; index++)
        {
            var section = sections[index];
            var rowOffset = index * SectionLength;
            var architecture = section.Environment switch
            {
                HighwayDistrict.Residential => new Architecture(CourtyardGround, RowHouseWall, 1.05f, 29),
                HighwayDistrict.Industrial => new Architecture(FoundryGround, FoundryHallWall, 1.62f, 29),
                _ => new Architecture(FieldGround, GranaryWall, 1.20f, 23)
            };
            PlaceBlock(side: 1);
            PlaceBlock(side: -1);

            void PlaceBlock(int side)
            {
                var choices = HighwayGeometry.Mix(section.Seed, section.Number ^ (side > 0 ? 0x38c1L : 0x4e19L));
                var streetRow = 20 + (int)(choices % 10);
                var rural = section.Environment == HighwayDistrict.Agricultural;
                var residential = section.Environment == HighwayDistrict.Residential;
                if (!rural || ((choices >> 5) & 1) == 0)
                    streetRow = PlaceStreet(streetRow, side, choices);

                if (rural)
                {
                    PlaceLot(new(4, 7, 4, 9 + (int)(choices % 7), 1 + (int)(choices % 2), Roofline.Gabled), side);
                    PlaceLot(new(streetRow + 4, 10, 6, 14 + (int)(choices % 5), 3 + (int)((choices >> 8) % 3),
                        Roofline.Gabled), side);
                    return;
                }

                var frontage = residential ? 7 + (int)(choices % 4) : 12;
                var firstFloors = residential ? 2 + (int)((choices >> 9) % 4) : 2 + (int)((choices >> 9) % 3);
                var firstFrontage = Math.Min(frontage, streetRow - 4);
                PlaceLot(new(streetRow - firstFrontage - 2, firstFrontage, residential ? 5 : 7,
                    4 + (int)((choices >> 11) % 5), firstFloors, Roofline.Gabled, Entrance.LastRow), side);

                var secondFloors = residential ? 3 + (int)((choices >> 14) % 5) : 2 + (int)((choices >> 14) % 3);
                PlaceLot(new(streetRow + 3, frontage + 1, residential ? 6 : 9,
                    6 + (int)((choices >> 17) % 6), secondFloors, Roofline.Stepped, Entrance.FirstRow), side);

                var tall = section.Number == 0 || ((choices >> 21) % 3 == 0);
                var towerRow = ((choices >> 24) & 1) == 0 ? 8 : streetRow + 5;
                var skylineFloors = residential ? 12 + (int)((choices >> 27) % 7) : 8 + (int)((choices >> 27) % 5);
                PlaceLot(new(towerRow, 9, 8, 16 + (int)((choices >> 30) % 7),
                    tall ? skylineFloors : 3 + (int)((choices >> 27) % 4),
                    tall ? Roofline.Tower : Roofline.Flat), side);
            }

            int PlaceStreet(int preferredRow, int side, ulong choices)
            {
                // Try nearby gaps when an existing portal pier or landmark occupies the mouth.
                for (var attempt = 0; attempt < 6; attempt++)
                {
                    var start = 13 + (preferredRow - 13 + attempt * 5) % 19;
                    var y = rowOffset + start;
                    var edge = RoadEdge(y - 1, y + 3, side);
                    var limit = side > 0 ? WindowWidth - 3 : 2;
                    var depth = Math.Min(architecture.StreetDepth + (int)(choices % 4), Math.Abs(limit - edge));
                    if (depth < 10 || (limit - edge) * side < 0) continue;
                    var end = edge + side * depth;
                    if (!CrossStreetFits(y, end, side)) continue;

                    for (var row = y - 1; row <= y + 2; row++)
                    {
                        var entrance = RoadEdge(row, row + 1, side) + side;
                        if (row == y || row == y + 1) tiles[entrance][row] = MedianBarrier;
                        for (var x = entrance + side; x != end + side; x += side)
                            tiles[x][row] = row == y - 1 || row == y + 2 ? SideStreetWalk : SideStreetRoad;
                    }

                    if (depth >= 22) PlaceRearStreet(y, end - 2 * side, side);
                    PlaceStreetLife(y, edge, depth, side, choices);
                    return start;
                }
                return preferredRow;
            }

            bool CrossStreetFits(int y, int end, int side)
            {
                for (var row = y - 1; row <= y + 2; row++)
                {
                    var entrance = RoadEdge(row, row + 1, side) + side;
                    if (tiles[entrance][row] is not (ResidentialFence or StoneWall or FoundryPanel or FieldWall or NeighborhoodGate))
                        return false;
                    for (var x = entrance + side; x != end + side; x += side)
                    {
                        if (!CanPave(tiles[x][row])) return false;
                    }
                }
                return true;
            }

            void PlaceRearStreet(int y, int x, int side)
            {
                Extend(-1, y - 2);
                Extend(1, y + 3);

                void Extend(int direction, int start)
                {
                    for (var row = start; row > rowOffset + 3 && row < rowOffset + 44 && Math.Abs(row - y) <= 13;
                         row += direction)
                    {
                        if (!CanPave(tiles[x - side][row]) || !CanPave(tiles[x][row]) || !CanPave(tiles[x + side][row])) break;
                        tiles[x - side][row] = SideStreetWalk;
                        tiles[x][row] = SideStreetRoad;
                        tiles[x + side][row] = SideStreetWalk;
                        tiles[x][direction < 0 ? y - 1 : y + 2] = SideStreetRoad;
                    }
                }
            }

            void PlaceStreetLife(int y, int edge, int depth, int side, ulong choices)
            {
                tiles[edge + 4 * side][y - 1] = SideStreetPedestrian;
                if (depth >= 15) tiles[edge + 11 * side][y + 2] = SideStreetPedestrian;
                Park(5, y + 1, choices);
                if (depth >= 20) Park(15, y, choices >> 9);

                void Park(int distance, int row, ulong style)
                {
                    var x = edge + distance * side;
                    var leadingEast = ((style & 1) == 0) == (side > 0);
                    parkedCars.Add(new(new(x + .5f, row + .5f), leadingEast ? 0 : 180,
                        HighwayDistricts.TrafficModel(section.Environment, style >> 1), (style & 8) != 0));
                }
            }

            bool CanPave(int tile) => tile == architecture.Ground ||
                tile is Wheat or HoodedPedestrian or FoundryWorker or FieldWorker or RoadsideShrine or BannerImperial or ParkedTruck;

            int RoadEdge(int firstRow, int endRow, int side)
            {
                var edge = side > 0 ? 0 : WindowWidth;
                for (var y = firstRow; y < endRow; y++)
                    edge = side > 0 ? Math.Max(edge, roadsideBounds[y].Right) : Math.Min(edge, roadsideBounds[y].Left);
                return edge;
            }

            void PlaceLot(Lot lot, int side)
            {
                var firstRow = rowOffset + lot.Row;
                var endRow = rowOffset + Math.Min(SectionLength - 1, lot.Row + lot.Frontage);
                if (endRow - firstRow < 5) return;
                var roadEdge = RoadEdge(firstRow, endRow, side);
                var firstX = side > 0 ? roadEdge + lot.Setback : Math.Max(1, roadEdge - lot.Setback - lot.Depth + 1);
                var endX = side > 0 ? Math.Min(WindowWidth - 1, firstX + lot.Depth) : roadEdge - lot.Setback + 1;
                if (endX - firstX < (lot.Roof == Roofline.Tower ? 6 : 3)) return;

                // Moving the whole lot outward keeps its façades straight through a highway bend.
                while (!Fits())
                {
                    firstX += side;
                    endX += side;
                    if (firstX < 1 || endX >= WindowWidth) return;
                }

                var frontX = side > 0 ? firstX : endX - 1;
                var doorX = lot.Door == Entrance.Highway ? frontX : firstX + (endX - firstX) / 2;
                var doorY = lot.Door switch
                {
                    Entrance.FirstRow => firstRow,
                    Entrance.LastRow => endRow - 1,
                    _ => firstRow + (endRow - firstRow) / 2
                };
                for (var y = firstRow; y < endRow; y++)
                for (var x = firstX; x < endX; x++)
                {
                    var along = Math.Min(y - firstRow, endRow - 1 - y);
                    var across = Math.Min(x - firstX, endX - 1 - x);
                    var entry = x == doorX && y == doorY &&
                        section.Environment != HighwayDistrict.Agricultural;
                    tiles[x][y] = entry ? ArcadeEntranceWall : architecture.Wall;
                    buildings[y * WindowWidth + x] = Column(lot, architecture, along, across);
                }

                bool Fits()
                {
                    for (var y = firstRow; y < endRow; y++)
                    for (var x = firstX; x < endX; x++)
                    {
                        var tile = tiles[x][y];
                        if (tile != architecture.Ground && tile != Wheat) return false;
                    }
                    return true;
                }
            }
        }
        return (buildings, parkedCars.ToArray());
    }

    private static BuildingColumn Column(Lot lot, Architecture architecture, int along, int across)
    {
        var inset = Math.Min(along, across);
        var storey = architecture.StoreyHeight;
        var eaves = 1f + lot.Floors * storey;
        if (lot.Roof == Roofline.Tower)
        {
            return inset switch
            {
                0 => new(1f + Math.Min(lot.Floors, 3) * storey, architecture.Wall, storey),
                1 => new(1f + lot.Floors / 2 * storey, TowerButtressWall, storey),
                2 => new(eaves, TowerWindowWall, storey),
                _ => new(eaves + .7f + Math.Min(2, inset - 2) * 1.15f, CopperCrownWall, 1.45f)
            };
        }

        var rise = lot.Roof switch
        {
            Roofline.Gabled => Math.Min(along, 4) * .42f,
            Roofline.Stepped => Math.Min(inset, 2) * storey,
            _ => 0f
        };
        var buttress = inset == 0 && (along == 0 && across == 0 || across == 0 && along % 4 == 0);
        var material = buttress ? TowerButtressWall : architecture.Wall;
        return new(eaves + rise, material, storey);
    }
}
