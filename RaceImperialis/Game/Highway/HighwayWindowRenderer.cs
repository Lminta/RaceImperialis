using System.Numerics;
using WolfSlop.Engine.Graphics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

/// <summary>Shares a window's render geometry across lighting phases.</summary>
internal sealed class HighwayWindowRenderer(TileMap map, HighwayWindow window)
{
    private readonly RenderMap _geometry = BuildGeometry(map, window);

    public IReadOnlyList<(long Section, Vector3 Position)> BarricadeBeacons { get; private set; } = [];

    public RenderMap Render(HighwayDayPhase phase, HighwayDistrict district)
    {
        var daylight = HighwayDaylight.For(phase, district);
        var sealedTunnel = window.Sections[0].Scenery.Transition is { } tunnel && tunnel.FirstSection == window.FirstSection;
        var atNight = phase == HighwayDayPhase.Night;
        var (lights, beacons) = atNight ? HighwayWindowLighting.Build(window) : ([], []);
        BarricadeBeacons = Array.AsReadOnly(beacons);
        return _geometry with
        {
            Sky = daylight.Sky,
            FogColor = sealedTunnel ? new(.105f, .108f, .115f) : daylight.Fog,
            Lighting = sealedTunnel ? daylight.Lighting with { SkyBrightness = 0 } : daylight.Lighting,
            Sprites = atNight ? _geometry.Sprites : Array.AsReadOnly(_geometry.Sprites.Select(sprite => sprite with { Emissive = 0 }).ToArray()),
            Lights = Array.AsReadOnly(lights)
        };
    }

    private static RenderMap BuildGeometry(TileMap map, HighwayWindow window)
    {
        var road = new Vector2[WindowLength + 1];
        var ramps = new Vector2[road.Length];
        var opposing = new Vector2[road.Length];
        var opposingRamps = new Vector2[road.Length];
        for (var y = 0; y < road.Length; y++)
        {
            var section = window.Sections[y / SectionLength];
            var fraction = (y % SectionLength) / (float)SectionLength;
            road[y] = Markings(section.Road, fraction);
            opposing[y] = Markings(section.Opposing, fraction);
            if (section.Ramp is { } ramp) ramps[y] = Markings(ramp, fraction);
            if (section.OpposingRamp is { } opposingRamp) opposingRamps[y] = Markings(opposingRamp, fraction);
        }
        var sign = (SpriteDefinition)map.Objects[GantrySignSprite];
        var sprites = map.RendererMap.Sprites.Concat(BuildGantrySigns(window, sign, road, opposing));
        return map.RendererMap with
        {
            Textures = map.FullTextures,
            Sprites = Array.AsReadOnly(sprites.ToArray()),
            UpperCells = Array.AsReadOnly(HighwayStructures.Build(window, map)),
            RoadMarkings = Array.AsReadOnly(road),
            RampMarkings = Array.AsReadOnly(ramps),
            OpposingRoadMarkings = Array.AsReadOnly(opposing),
            OpposingRampMarkings = Array.AsReadOnly(opposingRamps),
            RoadLaneWidth = LaneWidth
        };
    }

    private static Vector2 Markings(RoadSection section, float fraction)
    {
        var road = section.Sample(fraction);
        return new(road.Center, road.NominalHalfWidth);
    }

    private static IEnumerable<Sprite> BuildGantrySigns(HighwayWindow window, SpriteDefinition definition,
        Vector2[] road, Vector2[] opposing)
    {
        for (var index = 0; index < SectionsPerWindow; index++)
        {
            var section = window.Sections[index];
            if (!section.HasArch) continue;

            var front = index * SectionLength + section.ArchFrontRow;
            var rear = front + 2;
            yield return GantrySign(definition, road[front].X, front - .04f);
            yield return GantrySign(definition, opposing[rear].X, rear + .04f);
        }
    }

    private static Sprite GantrySign(SpriteDefinition definition, float x, float y) =>
        new(new(x, y), definition.TextureLayer, 0)
        {
            Kind = SpriteKind.PlaneNormalY | SpriteKind.FixedPlane,
            Scale = new(2.65f, .88f),
            Elevation = HighwayStructures.ArchSoffitZ + .10f,
            Emissive = definition.Emissive
        };
}
