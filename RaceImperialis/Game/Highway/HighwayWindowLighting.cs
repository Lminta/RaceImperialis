using System.Numerics;
using WolfSlop.Engine.Graphics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayObjects;
using static RaceImperialis.Game.HighwayStructures;

namespace RaceImperialis.Game;

internal static class HighwayWindowLighting
{
    public static (Light[] Lights, (long Section, Vector3 Position)[] Beacons) Build(HighwayWindow window)
    {
        var lights = new List<Light>();
        var beacons = new List<(long Section, Vector3 Position)>();
        var cells = window.Tiles;
        for (var index = 0; index < SectionsPerWindow; index++)
        {
            var section = window.Sections[index];
            var scenery = section.Scenery;
            for (var row = 0; row < SectionLength; row++)
            {
                var y = index * SectionLength + row;
                if (y == 0 || y == WindowLength - 1) continue;

                var fraction = (row + .5f) / SectionLength;
                var road = section.Road.Sample(fraction);
                var opposing = section.Opposing.Sample(fraction);
                var midpointX = (road.Center + opposing.Center) * .5f;
                for (var x = 1; x < WindowWidth - 1; x++)
                {
                    var position = new Vector2(x + .5f, y + .5f);
                    switch (cells[x][y])
                    {
                        case Lantern:
                            var inwardX = position.X > midpointX ? -.32f : .32f;
                            lights.Add(Light.Spot(new(position, 2.35f), new(inwardX, 0, -1), new(1, .77f, .48f),
                                1.02f, 11.5f, 28, 58, falloffRadius: 1.8f));
                            break;
                        case RoadsideShrine:
                            lights.Add(Light.Point(new(position, 2.35f), new(1, .70f, .28f), 1.15f, 14, falloffRadius: 1.8f));
                            break;
                        case Brazier:
                            lights.Add(Light.Point(new(position, 1.45f), new(1, .48f, .14f), 1.18f, 12, falloffRadius: 1.5f));
                            break;
                        case Barricade or TunnelBarricade or UnderpassBarricade:
                            beacons.Add((section.Number, new(position, 1.06f)));
                            break;
                    }
                }

                if (section.HasArch && row == section.ArchFrontRow)
                {
                    var color = new Vector3(.98f, .84f, .66f);
                    var height = ArchSoffitZ - .08f;
                    lights.Add(Overhead(road, y + .9f, height, 2.2f, 1.6f, color, .82f, 13));
                    lights.Add(Overhead(opposing, y + .9f, height, 1.8f, 1.6f, color, .76f, 12));
                }

                if (!scenery.IsCovered(row)) continue;
                if (scenery.IsDecorRow(row)) AddSconces(lights, cells, y, scenery.Style);
                var stripRow = scenery.Style == TunnelStyle.Bridge ? row is 10 or 34 : row % 12 == 6;
                if (!stripRow) continue;

                var ceiling = scenery.Style switch
                {
                    TunnelStyle.Bridge => BridgeSoffitZ,
                    TunnelStyle.Building => BuildingSoffitZ,
                    _ => 1f
                };
                var stripColor = scenery.Style == TunnelStyle.Mountain ? new Vector3(1, .88f, .68f) : new(.51f, .84f, 1);
                var length = scenery.Style == TunnelStyle.Bridge ? 2.2f : 1f;
                var stripHeight = ceiling - .08f;
                lights.Add(Overhead(road, y + .5f, stripHeight, 2.2f, length, stripColor, 1.05f, 12));
                lights.Add(Overhead(opposing, y + .5f, stripHeight, 1.8f, length, stripColor, .95f, 11));
            }
        }
        return (lights.ToArray(), beacons.ToArray());
    }

    private static Light Overhead(RoadCrossSection road, float y, float height, float minimumWidth, float length,
        Vector3 color, float intensity, float range) =>
        Light.Area(new(road.Center, y, height), -Vector3.UnitZ, new(MathF.Max(minimumWidth, road.HalfWidth * 1.4f), length),
            color, intensity, range, Vector3.UnitX, twoSided: true, falloffRadius: 2.2f);

    private static void AddSconces(List<Light> lights, int[][] cells, int y, TunnelStyle style)
    {
        var height = style == TunnelStyle.Mountain ? .58f : .68f;
        var color = new Vector3(1, .74f, .43f);
        for (var x = 1; x < WindowWidth - 1; x++)
        {
            var open = cells[x][y] is TunnelRoad or TunnelShoulder or UnderpassRoad or UnderpassShoulder
                or TunnelDecorRight or TunnelDecorLeft or UnderpassDecorRight or UnderpassDecorLeft;
            if (!open) continue;
            if (cells[x + 1][y] is TunnelWall or PortalWall)
                lights.Add(Light.Point(new(x + .72f, y + .5f, height), color, .98f, 8.5f, falloffRadius: 1.25f));
            if (cells[x - 1][y] is TunnelWall or PortalWall)
                lights.Add(Light.Point(new(x + .28f, y + .5f, height), color, .98f, 8.5f, falloffRadius: 1.25f));
        }
    }
}
