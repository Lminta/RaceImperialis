using System.Numerics;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

/// <summary>A seeded, forward-streaming road in a bounded tile map.</summary>
public sealed class GeneratedHighway : IMap
{
    public const int DefaultSeed = 1;
    public const int SectionLength = 48;
    public const int WindowWidth = 21;
    public const int WindowLength = 7 * SectionLength;
    public const float MaxRenderDistance = 120;
    private const long InitialSection = -3;
    private const int AdvanceAt = 4 * SectionLength;
    private const int StartOffset = 16;
    private const int Road = 3000, LaneLine = 3001, Shoulder = 3002;
    private const int TunnelRoad = 3003, TunnelLine = 3004, TunnelShoulder = 3005;
    private const int StoneWall = 3006, IndustrialWall = 3007, TunnelWall = 3008, PortalWall = 3009;
    private const int Lantern = 3010, Obelisk = 3011, LanternSprite = 3012, ObeliskSprite = 3013;

    private enum District { Boulevard, Tunnel, Industrial }

    private readonly TileMap _map;
    private readonly TextureCatalog _textures;

    private GeneratedHighway(int seed, TileMap map)
    {
        Seed = seed;
        _map = map;
        _textures = map.RendererMap.Textures;
        RendererMap = map.RendererMap;
    }

    public int Seed { get; }
    public long FirstSection { get; private set; } = InitialSection;
    public ActorStartDefinition Spawn => _map.Spawn;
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

    internal static async Task<GeneratedHighway> LoadAsync(IAssetSource assets, RendererSettings settings, int seed,
        CancellationToken cancellationToken)
    {
        const string objectDirectory = "../objects/highway/";
        var definition = new MapDefinition
        {
            Objects = new()
            {
                [Road] = objectDirectory + "passage-road.json",
                [LaneLine] = objectDirectory + "passage-lane-line.json",
                [Shoulder] = objectDirectory + "passage-shoulder.json",
                [TunnelRoad] = objectDirectory + "passage-tunnel.json",
                [TunnelLine] = objectDirectory + "passage-tunnel-line.json",
                [TunnelShoulder] = objectDirectory + "passage-tunnel-shoulder.json",
                [StoneWall] = objectDirectory + "wall-stone.json",
                [IndustrialWall] = objectDirectory + "wall-industrial.json",
                [TunnelWall] = objectDirectory + "wall-tunnel.json",
                [PortalWall] = objectDirectory + "wall-portal.json",
                [Lantern] = objectDirectory + "group-lantern.json",
                [Obelisk] = objectDirectory + "group-obelisk.json",
                [LanternSprite] = objectDirectory + "sprite-lantern.json",
                [ObeliskSprite] = objectDirectory + "sprite-obelisk.json"
            },
            WorldMap = BuildWindow(seed, InitialSection),
            Sky = new() { Texture = "textures/skyboxes/imperial-capital.jpg" },
            Music = new() { Tracks = ["music/alex-morgan-phonk-aggressive-drift-night-573644.mp3"] },
            Spawn = new()
            {
                Controller = "car", X = WindowWidth / 2f, Y = -InitialSection * SectionLength + StartOffset,
                DirectionX = 0, DirectionY = 1, MoveSpeed = 0, RotSpeed = 0
            }
        };
        // The opening window contains all districts and decorations, so it defines the session's GPU palette.
        var objects = await MapObjectLoader.LoadAsync(assets, "maps/generated-highway.json", definition, cancellationToken);
        return new(seed, new TileMap(definition, objects, settings.MaxMapWidth, settings.MaxMapHeight));
    }

    internal bool TryAdvance(ref Vector2 position)
    {
        if (position.Y < AdvanceAt) return false;
        var count = (long)((position.Y - AdvanceAt) / SectionLength) + 1;
        var nextSection = checked(FirstSection + count);
        _map.ReplaceMap(BuildWindow(Seed, nextSection));
        RendererMap = _map.RendererMap with { Textures = _textures };
        FirstSection = nextSection;
        position.Y -= count * SectionLength;
        return true;
    }

    private static int[][] BuildWindow(int seed, long firstSection)
    {
        var cells = new int[WindowWidth][];
        for (var x = 0; x < WindowWidth; x++) cells[x] = new int[WindowLength];

        for (var offset = 0; offset < WindowLength; offset += SectionLength)
        {
            var section = firstSection + offset / SectionLength;
            var district = GetDistrict(seed, section);
            var lanternOffset = (int)(Mix(seed, section) % 3);
            for (var row = 0; row < SectionLength; row++)
            {
                var y = offset + row;
                var end = y == 0 || y == WindowLength - 1;
                var portal = district == District.Tunnel && (row == 0 || row == SectionLength - 1);
                var wall = district switch
                {
                    District.Industrial => IndustrialWall,
                    District.Tunnel => portal ? PortalWall : TunnelWall,
                    _ => StoneWall
                };
                for (var x = 0; x < WindowWidth; x++)
                {
                    cells[x][y] = end || x <= 3 || x >= WindowWidth - 4 ? wall : x switch
                    {
                        4 or 16 when district == District.Tunnel => TunnelShoulder,
                        4 or 16 when district == District.Boulevard && row is 10 or 34 => Obelisk,
                        4 or 16 when row % 12 == 3 + lanternOffset => Lantern,
                        4 or 16 => Shoulder,
                        8 or 12 when district == District.Tunnel => TunnelLine,
                        8 or 12 => LaneLine,
                        _ => district == District.Tunnel ? TunnelRoad : Road
                    };
                }
            }
        }
        return cells;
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
