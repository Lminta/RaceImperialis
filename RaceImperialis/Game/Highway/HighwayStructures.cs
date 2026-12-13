using WolfSlop.Engine.Graphics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayGeometry;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

internal static class HighwayStructures
{
    internal const float BuildingSoffitZ = 1.38f;
    internal const float BridgeSoffitZ = 1.70f;
    internal const float ArchSoffitZ = 1.92f;

    internal static int RoadsideWidth(HighwayDistrict environment, TunnelStyle style, bool covered, bool arch)
    {
        if (arch) return 3;
        if (!covered) return 0;
        return style switch
        {
            TunnelStyle.Building => 16,
            TunnelStyle.Bridge => 7,
            _ => environment == HighwayDistrict.Agricultural ? WindowWidth : 5
        };
    }

    public static UpperCell[] Build(HighwayWindow window, TileMap map)
    {
        var upper = new UpperCell[WindowWidth * WindowLength];
        var cells = window.Tiles;
        var portalLintel = map.GetMaterialIndex(PortalLintelWall);
        var buildingFacade = map.GetMaterialIndex(BuildingFacadeWall);
        var bridgeDeck = map.GetMaterialIndex(BridgeDeckWall);
        var mountainRock = map.GetMaterialIndex(MountainRockWall);
        var masonryCover = map.GetMaterialIndex(MasonryCoverWall);
        int[] facadeWalls = [RowHouseWall, FoundryHallWall, GranaryWall, TowerWindowWall, CopperCrownWall, TowerButtressWall];
        var facadeMaterials = facadeWalls.ToDictionary(wall => wall, map.GetMaterialIndex);
        for (var index = 0; index < upper.Length; index++)
        {
            var building = window.RoadsideBuildings[index];
            if (building.Top <= 0) continue;
            upper[index] = new(1f, building.Top, facadeMaterials[building.Wall], building.StoreyHeight);
        }
        for (var index = 0; index < SectionsPerWindow; index++)
        {
            var profile = window.Sections[index];
            var section = profile.Number;
            var offset = index * SectionLength;
            var scenery = profile.Scenery;
            var (district, style, transition) = scenery;
            if (district != SceneryKind.Tunnel && !profile.HasArch) continue;

            for (var row = 0; row < SectionLength; row++)
            {
                var y = offset + row;
                if (y <= 0 || y >= WindowLength - 1) continue;
                var isArch = profile.IsArchRow(row);
                if (!isArch && !scenery.IsCovered(row)) continue;
                var outsideLimit = RoadsideWidth(profile.Environment, style, covered: true, isArch);

                var fraction = (row + .5f) / SectionLength;
                var road = profile.Road.Sample(fraction);
                var opposing = profile.Opposing.Sample(fraction);
                var (opposingLeft, right) = OuterShoulders(road, opposing);

                var rowBase = y * WindowWidth;
                if (isArch)
                {
                    for (var x = 1; x < WindowWidth - 1; x++)
                    {
                        var outsideDist = x < opposingLeft ? opposingLeft - x : x > right ? x - right : 0;
                        if (outsideDist > outsideLimit) continue;
                        var isSupportWall = cells[x][y] is TunnelWall or PortalWall or StoneWall or IndustrialWall;
                        var idx = rowBase + x;
                        upper[idx] = outsideDist == 0
                            ? (isSupportWall
                                ? new(1f, 5.25f, portalLintel, 0f)
                                : new(ArchSoffitZ, 4.55f, bridgeDeck, 0f))
                            : new(1f, outsideDist <= 2 ? 8.4f : 5.85f, portalLintel, 0f);
                    }
                    continue;
                }

                var distFromEnd = Math.Min(row, SectionLength - 1 - row);
                var midX = (opposingLeft + right) * 0.5f;
                for (var x = 1; x < WindowWidth - 1; x++)
                {
                    var outsideDist = x < opposingLeft ? opposingLeft - x : x > right ? x - right : 0;
                    if (outsideDist > outsideLimit) continue;
                    var isSupportWall = cells[x][y] is TunnelWall or PortalWall or StoneWall or IndustrialWall;
                    var idx = rowBase + x;
                    switch (style)
                    {
                        case TunnelStyle.Building:
                        {
                            if (outsideDist == 0)
                            {
                                var bottomZ = isSupportWall ? 1f : BuildingSoffitZ;
                                if (distFromEnd == 0)
                                    upper[idx] = new(bottomZ, 2.68f, portalLintel, 0f);
                                else if (distFromEnd <= 4)
                                    upper[idx] = new(bottomZ, 5.2f, buildingFacade, 1.65f);
                                else if (distFromEnd <= 11)
                                    upper[idx] = new(bottomZ, 7.2f, buildingFacade, 1.65f);
                                else
                                {
                                    var domePeak = distFromEnd >= 16 && MathF.Abs(x - midX) <= 6.5f ? 12.2f : 9.8f;
                                    upper[idx] = new(bottomZ, domePeak, buildingFacade, 1.65f);
                                }
                            }
                            else if (distFromEnd == 0 && outsideDist <= 2)
                            {
                                upper[idx] = new(1f, 3.65f, portalLintel, 0f);
                            }
                            else if (distFromEnd <= 4 && outsideDist <= 5)
                            {
                                upper[idx] = new(1f, 7.4f, buildingFacade, 1.65f);
                            }
                            else if (outsideDist <= 6)
                            {
                                upper[idx] = new(1f, 6.4f, buildingFacade, 1.65f);
                            }
                            else
                            {
                                var wingTop = distFromEnd <= 4 ? 3.9f : 4.8f;
                                upper[idx] = new(1f, wingTop, buildingFacade, 1.65f);
                            }
                            break;
                        }
                        case TunnelStyle.Bridge:
                        {
                            if (outsideDist == 0)
                            {
                                upper[idx] = isSupportWall
                                    ? new(1f, 3.40f, portalLintel, 0f)
                                    : new(BridgeSoffitZ, 3.05f, bridgeDeck, 0f);
                            }
                            else if (outsideDist <= 3)
                            {
                                upper[idx] = new(1f, 3.85f, portalLintel, 0f);
                            }
                            else
                            {
                                var isViaductPier = (outsideDist - 4) % 8 is 6 or 7;
                                upper[idx] = isViaductPier
                                    ? new(1f, 3.70f, portalLintel, 0f)
                                    : new(BridgeSoffitZ, 3.05f, bridgeDeck, 0f);
                            }
                            break;
                        }
                        case TunnelStyle.Mountain:
                        {
                            if (profile.Environment != HighwayDistrict.Agricultural)
                            {
                                var portal = scenery.IsPortal(section, row);
                                var top = portal ? 2.55f : outsideDist is 0 or 1 ? 3.5f : 2.9f;
                                upper[idx] = new(1f, top, portal ? portalLintel : masonryCover, portal ? 0f : 1.1f);
                            }
                            else if (transition != null && !scenery.IsPortal(section, row))
                            {
                                upper[idx] = new(1f, outsideDist <= 4 ? 4.2f : 5.6f, mountainRock, 3.6f);
                            }
                            else if (scenery.IsPortal(section, row))
                            {
                                if (outsideDist == 0)
                                    upper[idx] = new(1f, 2.28f, portalLintel, 0f);
                                else if (outsideDist <= 2)
                                    upper[idx] = new(1f, 2.90f, portalLintel, 0f);
                                else
                                    upper[idx] = new(1f, MountainHeight(profile.Seed, section, row, x, outsideDist, isPortalEdge: true),
                                        mountainRock, 3.6f);
                            }
                            else
                            {
                                upper[idx] = new(1f, MountainHeight(profile.Seed, section, row, x, outsideDist, isPortalEdge: false),
                                    mountainRock, 3.6f);
                            }
                            break;
                        }
                    }
                }
            }
        }
        return upper;
    }

    private static float MountainHeight(int seed, long section, int row, int x, int outsideDist, bool isPortalEdge)
    {
        var alongT = MathF.Sin((row + 0.5f) / SectionLength * MathF.PI);
        var saddle = MathF.Pow(MathF.Min(outsideDist, 28) / 28f, 1.15f) * (isPortalEdge ? 2.8f : 4.2f);
        var ridgeBase = isPortalEdge
            ? 2.8f + saddle
            : 3.1f + 6.8f * MathF.Pow(alongT, 0.78f) + saddle * (0.55f + 0.45f * alongT);
        // Smooth, sweeping multi-harmonic geological ridges instead of high-frequency voxel noise.
        var phase = (Mix(seed, section ^ 0x4f1bbcdcL) & 0xFF) / 255f * MathF.Tau;
        var wave1 = MathF.Sin(x * 0.14f + row * 0.11f + phase) * 1.15f;
        var wave2 = MathF.Cos(x * 0.27f - row * 0.19f + phase * 1.7f) * 0.65f;
        var shoulder = (Mix(seed, (section << 16) ^ ((long)(row / 7) << 8) ^ (uint)(x / 7)) & 0xFF) / 255f - 0.5f;
        var relief = (wave1 + wave2 + shoulder * 1.1f) * (isPortalEdge ? 0.55f : 1.0f);
        var terraced = MathF.Round((ridgeBase + relief) / 0.65f) * 0.65f;
        return Math.Clamp(terraced, isPortalEdge ? 2.6f : 2.9f, 13.6f);
    }
}
