using System.Numerics;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

/// <summary>A seeded highway that streams both directions in a bounded tile map.</summary>
public sealed class GeneratedHighway : IMap
{
    public const int DefaultSeed = 1;
    public const int SectionLength = 48;
    public const int WindowWidth = 89;
    public const int WindowLength = SectionsPerWindow * SectionLength;
    public const float MaxRenderDistance = 120;
    internal const int SectionsPerWindow = 7;
    internal const int MaxLanes = 4;
    internal const int FirstLane = -1, LastLane = FirstLane + MaxLanes - 1;
    internal const float WallClearance = .5f;
    internal const float PaintedMedianLimit = 1.5f;
    internal const float LaneWidth = 3.6f / CarSettings.MetersPerBlock;
    internal const float MinimumMergeLaneWidth = LaneWidth * .9875f;
    private const long InitialSection = -3;
    private const int AdvanceAt = 4 * SectionLength;
    private const int RetreatAt = 128;
    private const int StartOffset = 16;

    internal enum TunnelStyle { Building, Bridge, Mountain }

    internal readonly record struct RoadCrossSection(float Center, float NominalHalfWidth, float WidthScale)
    {
        // A row cuts across a bend at an angle. Widen its X span to preserve the width across the road.
        public float HalfWidth => NominalHalfWidth * WidthScale;
        public float LeftEdge => Center - HalfWidth;
        public float RightEdge => Center + HalfWidth;
        public float LaneSpacing => LaneWidth * WidthScale;

        // The partial lane at a taper is shoulder until there is room for the whole lane.
        public float WidthOfLane(int lane) =>
            Math.Clamp(2 * NominalHalfWidth - (lane - FirstLane) * LaneWidth, 0, LaneWidth);

        public int LaneCount => (int)((2 * NominalHalfWidth + LaneWidth - MinimumMergeLaneWidth) / LaneWidth);

        public float LaneCenter(int lane) =>
            Center - HalfWidth + (lane - FirstLane + .5f) * LaneSpacing;
    }

    private readonly HighwayRoute _route;
    private readonly TileMap _map;
    private readonly HighwayDayCycle _dayCycle;
    private HighwayWindow _window;
    private HighwayWindowRenderer _presentation;

    private GeneratedHighway(int seed, HighwayRoute route, TileMap map, HighwayWindow window, DayCycleSettings dayCycle)
    {
        Seed = seed;
        _route = route;
        _map = map;
        _window = window;
        _dayCycle = new(dayCycle);
        _presentation = new(map, window);
        RendererMap = _presentation.Render(DayPhase, District);
    }

    public int Seed { get; }
    public long FirstSection => _window.FirstSection;
    internal HighwayDayPhase DayPhase => _dayCycle.Phase;
    internal HighwayDistrict District { get; private set; } = HighwayDistrict.Residential;
    internal bool ArtificialLightsOn => DayPhase == HighwayDayPhase.Night;
    internal bool VehicleRunningLightsOn => DayPhase is HighwayDayPhase.Dusk or HighwayDayPhase.Night;
    internal IReadOnlyList<(long Section, Vector3 Position)> BarricadeBeacons => _presentation.BarricadeBeacons;
    internal Sprite[] CapturePedestrians(double seconds) => _presentation.CapturePedestrians(seconds);
    internal IReadOnlyList<ParkedCivilian> ParkedCars => _window.ParkedCars;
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

    private HighwaySection SectionAt(long section)
    {
        var index = section - FirstSection;
        return index >= 0 && index < SectionsPerWindow ? _window.Sections[index] : _route.GetSection(section);
    }

    private (HighwaySection Section, float Fraction) SectionAt(float localY)
    {
        var sections = localY / SectionLength;
        var index = (long)MathF.Floor(sections);
        return (SectionAt(FirstSection + index), sections - index);
    }

    internal RoadCrossSection RoadAt(float localY)
    {
        var (section, fraction) = SectionAt(localY);
        return section.Road.Sample(fraction);
    }

    internal RoadCrossSection? RampAt(float localY)
    {
        var (section, fraction) = SectionAt(localY);
        return section.Ramp?.Sample(fraction);
    }

    internal RoadCrossSection OpposingRoadAt(float localY)
    {
        var (section, fraction) = SectionAt(localY);
        return section.Opposing.Sample(fraction);
    }

    internal RoadCrossSection? OpposingRampAt(float localY)
    {
        var (section, fraction) = SectionAt(localY);
        return section.OpposingRamp?.Sample(fraction);
    }

    internal RoadCrossSection TrafficRoadAt(float y, int direction, bool usesRamp)
    {
        var (section, fraction) = SectionAt(y);
        var road = direction > 0 ? section.Road : section.Opposing;
        var ramp = direction > 0 ? section.Ramp : section.OpposingRamp;
        return (usesRamp ? ramp ?? road : road).Sample(fraction);
    }

    internal (int Lane, int Row, int ObjectId)? ObstacleAt(long section) => SectionAt(section).Obstacle;

    internal TunnelStyle? TunnelStyleAt(long section)
    {
        var scenery = SectionAt(section).Scenery;
        return scenery.Kind == SceneryKind.Tunnel ? scenery.Style : null;
    }

    internal HighwayDistrict DistrictAt(float localY) => SectionAt(localY).Section.Environment;

    internal void UpdateDistrict(float localY)
    {
        var district = DistrictAt(localY);
        if (district == District) return;
        District = district;
        RendererMap = _presentation.Render(DayPhase, District);
    }

    internal static async Task<GeneratedHighway> LoadAsync(IAssetSource assets, RendererSettings settings, int seed,
        DayCycleSettings dayCycle, CancellationToken cancellationToken)
    {
        dayCycle.Validate();
        var definition = await assets.ReadJsonAsync<MapDefinition>(MapPath, cancellationToken) with
        {
            Sky = HighwayDaylight.For(HighwayDayPhase.Day).Sky
        };
        if (definition.Objects is not { Count: > 0 })
            throw new InvalidDataException("The highway map needs an object palette.");

        // Load the full palette, including objects only used by later windows.
        var palette = definition with { WorldMap = [definition.Objects.Keys.ToArray()] };
        var objects = await MapObjectLoader.LoadAsync(assets, MapPath, palette, cancellationToken);
        if (!objects.TryGetValue(GantrySignSprite, out var sign) || sign is not SpriteDefinition)
            throw new InvalidDataException("The highway palette needs a gantry sign sprite.");

        var route = new HighwayRoute(seed);
        route.RetainWindow(InitialSection, 0);
        var window = new HighwayWindow(route, InitialSection);
        var map = new TileMap(definition with { WorldMap = window.Tiles }, objects, settings.MaxMapWidth, settings.MaxMapHeight);
        var highway = new GeneratedHighway(seed, route, map, window, dayCycle);
        highway.Spawn.Validate();
        if (!highway.NavigationMap.IsWalkable((int)highway.Spawn.X, (int)highway.Spawn.Y))
            throw new InvalidDataException("Highway spawn must be on the road.");
        return highway;
    }

    internal bool TryAdvance(ref Vector2 position)
    {
        if (position.Y >= RetreatAt && position.Y < AdvanceAt) return false;
        var count = position.Y >= AdvanceAt
            ? (long)((position.Y - AdvanceAt) / SectionLength) + 1
            : -(long)((RetreatAt - position.Y) / SectionLength) - 1;
        var nextSection = checked(FirstSection + count);
        _route.ObserveChoice(position, FirstSection, count);
        _route.RetainWindow(nextSection, count);
        var window = new HighwayWindow(_route, nextSection);
        _map.ReplaceMap(window.Tiles);
        _presentation = new(_map, window);
        RendererMap = _presentation.Render(DayPhase, District);
        _window = window;
        position.Y -= count * SectionLength;
        return true;
    }

    internal bool UpdateDayCycle(double drivingSeconds, float travelY) =>
        _dayCycle.Update(drivingSeconds, travelY, FirstSection, _route);

    internal void TryCompleteDayTransition(double drivingSeconds, Vector2 player, Vector2 camera)
    {
        if (_dayCycle.CanTransition(FirstSection) && IsCovered(player) && IsCovered(camera))
        {
            _dayCycle.Complete(drivingSeconds);
            RendererMap = _presentation.Render(DayPhase, District);
        }
    }

    private bool IsCovered(Vector2 position) =>
        RendererMap.IsCellCovered((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y));
}
