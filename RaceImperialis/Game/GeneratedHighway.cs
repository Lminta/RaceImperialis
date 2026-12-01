using System.Numerics;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

/// <summary>A seeded, forward-streaming road in a bounded tile map.</summary>
public sealed class GeneratedHighway : IMap
{
    public const int DefaultSeed = 1;
    public const int SectionLength = 48;
    public const int WindowWidth = 89;
    public const int WindowLength = 7 * SectionLength;
    public const float MaxRenderDistance = 120;
    private const long InitialSection = -3;
    private const int AdvanceAt = 4 * SectionLength;
    private const int StartOffset = 16;
    private const int SectionsPerGroup = 8;
    private const int StandardHalfWidth = 6, NarrowHalfWidth = 4, WideHalfWidth = 8;
    private const int Road = 3000, Shoulder = 3002;
    private const int TunnelRoad = 3003, TunnelShoulder = 3005;
    private const int StoneWall = 3006, IndustrialWall = 3007, TunnelWall = 3008, PortalWall = 3009;
    private const int Lantern = 3010, Obelisk = 3011, LanternSprite = 3012, ObeliskSprite = 3013;
    private const int Barricade = 3014, RoadCrate = 3015, TunnelBarricade = 3016, TunnelRoadCrate = 3017;
    private const int Bastion = 3020, Spire = 3021, BastionSprite = 3022, SpireSprite = 3023;

    private enum District { Boulevard, Tunnel, Industrial }

    private readonly record struct RoadSection(float StartCenter, float EndCenter, int StartHalfWidth, int EndHalfWidth)
    {
        public (float Center, float HalfWidth) Sample(float t)
        {
            // Match both tangent and curvature to the neighboring section at the seam.
            var blend = t * t * t * (t * (6 * t - 15) + 10);
            return (StartCenter + (EndCenter - StartCenter) * blend,
                StartHalfWidth + (EndHalfWidth - StartHalfWidth) * blend);
        }
    }

    private readonly TileMap _map;
    private readonly TextureCatalog _textures;

    private GeneratedHighway(int seed, TileMap map)
    {
        Seed = seed;
        _map = map;
        _textures = map.RendererMap.Textures;
        RendererMap = PrepareRenderMap(InitialSection);
    }

    public int Seed { get; }
    public long FirstSection { get; private set; } = InitialSection;
    public ActorStartDefinition Spawn { get; } = new()
    {
        Controller = "car", X = WindowWidth / 2f, Y = -InitialSection * SectionLength + StartOffset,
        DirectionX = 0, DirectionY = 1, MoveSpeed = 0, RotSpeed = 0
    };
    internal MusicDefinition? Music => _map.Music;
    public RenderMap RendererMap { get; private set; }
    public NavigationMap NavigationMap => _map.NavigationMap;
    public ulong Revision => _map.Revision;
    public int[][] WorldMap => _map.WorldMap;
    public string GetImpactMaterial(int x, int y) => _map.GetImpactMaterial(x, y);
    public bool Interact(Vector2 position, Vector2 direction, float radius) => false;
    public void UpdateDoors(float milliseconds, Vector2 position, float radius) { }

    public double DistanceAt(Vector2 localPosition) =>
        (double)FirstSection * SectionLength + localPosition.Y - StartOffset;

    internal (float Center, float HalfWidth) RoadAt(float localY)
    {
        var localSection = (long)MathF.Floor(localY / SectionLength);
        return GetRoadSection(Seed, FirstSection + localSection).Sample(localY / SectionLength - localSection);
    }

    internal (int Lane, int Row, int ObjectId)? ObstacleAt(long section) => GetObstacle(Seed, section);

    internal static async Task<GeneratedHighway> LoadAsync(IAssetSource assets, RendererSettings settings, int seed,
        CancellationToken cancellationToken)
    {
        const string objectDirectory = "../objects/highway/";
        var definition = new MapDefinition
        {
            Objects = new()
            {
                [Road] = objectDirectory + "passage-road.json",
                [Shoulder] = objectDirectory + "passage-shoulder.json",
                [TunnelRoad] = objectDirectory + "passage-tunnel.json",
                [TunnelShoulder] = objectDirectory + "passage-tunnel-shoulder.json",
                [StoneWall] = objectDirectory + "wall-stone.json",
                [IndustrialWall] = objectDirectory + "wall-industrial.json",
                [TunnelWall] = objectDirectory + "wall-tunnel.json",
                [PortalWall] = objectDirectory + "wall-portal.json",
                [Lantern] = objectDirectory + "group-lantern.json",
                [Obelisk] = objectDirectory + "group-obelisk.json",
                [LanternSprite] = objectDirectory + "sprite-lantern.json",
                [ObeliskSprite] = objectDirectory + "sprite-obelisk.json",
                [Barricade] = objectDirectory + "wall-barricade.json",
                [RoadCrate] = objectDirectory + "wall-road-crate.json",
                [TunnelBarricade] = objectDirectory + "wall-tunnel-barricade.json",
                [TunnelRoadCrate] = objectDirectory + "wall-tunnel-road-crate.json",
                [Bastion] = objectDirectory + "group-capital-bastion.json",
                [Spire] = objectDirectory + "group-capital-spire.json",
                [BastionSprite] = objectDirectory + "sprite-capital-bastion.json",
                [SpireSprite] = objectDirectory + "sprite-capital-spire.json"
            },
            WorldMap = BuildWindow(seed, InitialSection),
            Sky = new() { Texture = "textures/skyboxes/capital-city.jpg" },
            Music = new() { Tracks = ["music/alex-morgan-phonk-aggressive-drift-night-573644.mp3"] }
        };
        // Load objects for later windows as well. The opening window uses every texture, including both obstacle styles.
        var palette = definition with { WorldMap = [definition.Objects.Keys.ToArray()] };
        var objects = await MapObjectLoader.LoadAsync(assets, "maps/generated-highway.json", palette, cancellationToken);
        var highway = new GeneratedHighway(seed, new TileMap(definition, objects, settings.MaxMapWidth, settings.MaxMapHeight));
        highway.Spawn.Validate();
        if (!highway.NavigationMap.IsWalkable((int)highway.Spawn.X, (int)highway.Spawn.Y))
            throw new InvalidDataException("Highway spawn must be on the road.");
        return highway;
    }

    internal bool TryAdvance(ref Vector2 position)
    {
        if (position.Y < AdvanceAt) return false;
        var count = (long)((position.Y - AdvanceAt) / SectionLength) + 1;
        var nextSection = checked(FirstSection + count);
        _map.ReplaceMap(BuildWindow(Seed, nextSection));
        RendererMap = PrepareRenderMap(nextSection);
        FirstSection = nextSection;
        position.Y -= count * SectionLength;
        return true;
    }

    private RenderMap PrepareRenderMap(long firstSection)
    {
        var samples = new Vector2[WindowLength + 1];
        for (var y = 0; y < samples.Length; y++)
        {
            var road = GetRoadSection(Seed, firstSection + y / SectionLength)
                .Sample((y % SectionLength) / (float)SectionLength);
            samples[y] = new(road.Center, road.HalfWidth);
        }
        return _map.RendererMap with
        {
            Textures = _textures,
            FogColor = new(.28f, .36f, .42f),
            RoadMarkings = Array.AsReadOnly(samples)
        };
    }

    private static int[][] BuildWindow(int seed, long firstSection)
    {
        var cells = new int[WindowWidth][];
        for (var x = 0; x < WindowWidth; x++) cells[x] = new int[WindowLength];

        for (var offset = 0; offset < WindowLength; offset += SectionLength)
        {
            var section = firstSection + offset / SectionLength;
            var district = GetDistrict(seed, section);
            var roadSection = GetRoadSection(seed, section);
            var obstacle = GetObstacle(seed, section);
            var decoration = Mix(seed, section);
            var lanternOffset = (int)(decoration % 3);
            var landmarkRow = 24 + (int)((decoration >> 4) % 8);
            var landmarkSide = (decoration & 8) == 0 ? -1 : 1;
            for (var row = 0; row < SectionLength; row++)
            {
                var y = offset + row;
                var end = y == 0 || y == WindowLength - 1;
                var road = roadSection.Sample((row + .5f) / SectionLength);
                var center = (int)road.Center;
                var halfWidth = (int)MathF.Round(road.HalfWidth);
                var divider = (int)MathF.Round(halfWidth / 3f);
                var portal = district == District.Tunnel && (row == 0 || row == SectionLength - 1);
                var wall = district switch
                {
                    District.Industrial => IndustrialWall,
                    District.Tunnel => portal ? PortalWall : TunnelWall,
                    _ => StoneWall
                };
                for (var x = 0; x < WindowWidth; x++)
                {
                    var across = x - center;
                    var distanceFromCenter = Math.Abs(across);
                    if (!end && row == landmarkRow && across == landmarkSide * (halfWidth + 5) &&
                        district != District.Tunnel)
                    {
                        cells[x][y] = district == District.Industrial ? Bastion : Spire;
                        continue;
                    }
                    if (end || distanceFromCenter > halfWidth)
                    {
                        cells[x][y] = wall;
                        continue;
                    }

                    var lane = distanceFromCenter < divider ? 0 : Math.Sign(across);
                    cells[x][y] = distanceFromCenter switch
                    {
                        _ when distanceFromCenter == halfWidth && district == District.Tunnel => TunnelShoulder,
                        _ when distanceFromCenter == halfWidth && district == District.Boulevard && row is 10 or 34 => Obelisk,
                        _ when distanceFromCenter == halfWidth && row % 12 == 3 + lanternOffset => Lantern,
                        _ when distanceFromCenter == halfWidth => Shoulder,
                        _ when distanceFromCenter != divider && obstacle is { } block && lane == block.Lane &&
                            row >= block.Row && row < block.Row + 2 => block.ObjectId,
                        _ => district == District.Tunnel ? TunnelRoad : Road
                    };
                }
            }
        }
        return cells;
    }

    private static RoadSection GetRoadSection(int seed, long section)
    {
        const float center = WindowWidth / 2f;
        if (section <= 0) return new(center, center, StandardHalfWidth, StandardHalfWidth);

        var group = (section - 1) / SectionsPerGroup;
        var choice = Mix(seed, ~group);
        var shift = 22 + 3 * (int)((choice >> 1) % 3);
        var side = center + ((choice & 1) == 0 ? shift : -shift);
        return ((section - 1) % SectionsPerGroup) switch
        {
            0 => new(center, side, StandardHalfWidth, StandardHalfWidth),
            1 => new(side, side, StandardHalfWidth, StandardHalfWidth),
            2 => new(side, side, StandardHalfWidth, NarrowHalfWidth),
            3 => new(side, side, NarrowHalfWidth, NarrowHalfWidth),
            4 => new(side, center, NarrowHalfWidth, NarrowHalfWidth),
            5 => new(center, center, NarrowHalfWidth, WideHalfWidth),
            6 => new(center, center, WideHalfWidth, WideHalfWidth),
            _ => new(center, center, WideHalfWidth, StandardHalfWidth)
        };
    }

    private static (int Lane, int Row, int ObjectId)? GetObstacle(int seed, long section)
    {
        if (section < 0) return null;
        var choice = Mix(seed, ~section);
        if (section == 0)
            return ((choice & 1) == 0 ? -1 : 1, 38 + (int)(choice % 5), Barricade);

        // Use established lanes on straights, with space to see and pass each blockage.
        var slot = (section - 1) % SectionsPerGroup;
        if (slot is not (1 or 3 or 6) || slot == 1 && section != 2 && (choice & 4) == 0) return null;
        var crate = section == 2 || (choice & 8) != 0;
        var tunnel = GetDistrict(seed, section) == District.Tunnel;
        var objectId = tunnel ? (crate ? TunnelRoadCrate : TunnelBarricade) : (crate ? RoadCrate : Barricade);
        return ((int)(choice % 3) - 1, 22 + (int)((choice >> 8) % 5), objectId);
    }

    private static District GetDistrict(int seed, long section)
    {
        var slot = section % 3;
        if (section <= 0 || slot == 0) return District.Boulevard;
        var tunnelSlot = (Mix(seed, section / 3) & 1) == 0 ? 1 : 2;
        return slot == tunnelSlot ? District.Tunnel : District.Industrial;
    }

    // Use integer mixing so the same seed and section work across processes and runtimes.
    private static ulong Mix(int seed, long section)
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
