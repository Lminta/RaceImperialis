using System.Numerics;
using WolfSlop.Engine.Graphics;
using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

/// <summary>Shares a window's render geometry across lighting phases.</summary>
internal sealed class HighwayWindowRenderer(TileMap map, HighwayWindow window)
{
    private const string PedestrianTag = "roadside-pedestrian";
    private readonly RenderMap _geometry = BuildGeometry(map, window);
    private readonly Pedestrian[] _pedestrians = map.RendererMap.Sprites.Where(sprite => sprite.Tag == PedestrianTag)
        .Select(sprite => Pedestrian.Create(sprite, window)).ToArray();

    public IReadOnlyList<(long Section, Vector3 Position)> BarricadeBeacons { get; private set; } = [];

    public Sprite[] CapturePedestrians(double seconds)
    {
        if (_pedestrians.Length == 0) return [];
        var sprites = new Sprite[_pedestrians.Length];
        for (var i = 0; i < sprites.Length; i++) sprites[i] = _pedestrians[i].Pose(seconds);
        return sprites;
    }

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
        var sprites = map.RendererMap.Sprites.Where(sprite => sprite.Tag != PedestrianTag)
            .Select(sprite => AlignRoadsidePanel(window, sprite))
            .Concat(BuildGantrySigns(window, sign, road, opposing));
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

    private static Sprite AlignRoadsidePanel(HighwayWindow window, Sprite sprite)
    {
        if (sprite.OwnerCell == 0 || (sprite.Kind & SpriteKind.PlaneNormalX) == 0) return sprite;
        var tile = (int)(sprite.OwnerCell - 1);
        var x = tile % WindowWidth;
        var row = tile / WindowWidth;
        if (!IsFencePanel(window.Tiles[x][row])) return sprite;

        var right = x > window.RoadsideBounds[row].Right;
        var center = x + .5f;
        var start = JointAt(row - 1);
        var end = JointAt(row + 1);
        var span = new Vector2(end - start, 1f);
        return sprite with
        {
            Position = new((start + end) * .5f, sprite.Position.Y),
            Kind = SpriteKind.FixedPlane | SpriteKind.DirectionalPlane,
            RotationDegrees = MathF.Atan2(-span.X, span.Y) * 180f / MathF.PI,
            Scale = new(span.Length() + .06f, sprite.Scale.Y)
        };

        float JointAt(int neighborRow)
        {
            if (neighborRow <= 0 || neighborRow >= WindowLength - 1) return center;
            var bounds = window.RoadsideBounds[neighborRow];
            var neighbor = right ? bounds.Right + 1 : bounds.Left - 1;
            if (neighbor <= 0 || neighbor >= WindowWidth - 1) return center;

            var neighborTile = window.Tiles[neighbor][neighborRow];
            if (IsFencePanel(neighborTile)) return (center + neighbor + .5f) * .5f;
            return neighborTile is StoneWall or FoundryPanel or IndustrialWall or PortalWall or TunnelWall
                ? Math.Clamp(center, neighbor + .05f, neighbor + .95f)
                : center;
        }

        static bool IsFencePanel(int tile) => tile is ResidentialFence or NeighborhoodGate or FieldWall;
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

    private readonly record struct Pedestrian(Sprite Sprite, Vector2 Axis, float Back, float Ahead, double Phase)
    {
        public static Pedestrian Create(Sprite sprite, HighwayWindow window)
        {
            var x = (int)sprite.Position.X;
            var y = (int)sprite.Position.Y;
            var globalRow = window.FirstSection * SectionLength + y;
            var phase = (HighwayGeometry.Mix(x, globalRow) & 255) / 256.0 * Math.Tau;
            if (window.Tiles[x][y] == SideStreetPedestrian)
                return new(sprite, Vector2.UnitX, SidewalkRange(-1), SidewalkRange(1), phase);

            static float Range(int tile) => tile is CourtyardGround or FoundryGround or FieldGround ? 1.25f : .28f;
            return new(sprite, Vector2.UnitY, Range(window.Tiles[x][y - 1]), Range(window.Tiles[x][y + 1]), phase);

            float SidewalkRange(int step)
            {
                var distance = 1;
                while (distance <= 3 && window.Tiles[x + step * distance][y] == SideStreetWalk) distance++;
                return distance - .72f;
            }
        }

        public Sprite Pose(double seconds)
        {
            var angle = seconds * (.75 / Math.Max(1.5, Back + Ahead)) + Phase;
            var travel = (1 + (float)Math.Sin(angle)) * .5f;
            return Sprite with
            {
                Position = Sprite.Position + Axis * float.Lerp(-Back, Ahead, travel),
                Elevation = Sprite.Elevation + .019f * (float)Math.Abs(Math.Cos(angle) * Math.Sin(seconds * 11 + Phase))
            };
        }
    }
}
