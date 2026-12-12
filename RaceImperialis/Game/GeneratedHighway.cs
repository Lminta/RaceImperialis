using System.Numerics;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

/// <summary>A seeded highway that streams both directions in a bounded tile map.</summary>
public sealed class GeneratedHighway : IMap
{
    public const int DefaultSeed = 1;
    public const int SectionLength = 48;
    public const int WindowWidth = 89;
    public const int WindowLength = 7 * SectionLength;
    public const float MaxRenderDistance = 120;
    private const long InitialSection = -3;
    private const int AdvanceAt = 4 * SectionLength;
    private const int RetreatAt = 128;
    private const float OpposingHalfWidth = LaneWidth;
    private const int StartOffset = 16;
    private const int SectionsPerGroup = 12;
    private const int TransitionTunnelSections = WindowLength / SectionLength;
    private const int ExitSlot = 8, SplitSlot = 9, EntrySlot = 11;
    private const float RampHalfWidth = LaneWidth / 2;
    private const float RoadCenter = WindowWidth / 2f;
    internal const int MaxLanes = 4;
    internal const int FirstLane = -1, LastLane = FirstLane + MaxLanes - 1;
    internal const float WallClearance = .5f;
    private const float OuterShoulder = WallClearance + 1f / CarSettings.MetersPerBlock;
    private const float PillarClearance = .12f;
    internal const float PaintedMedianLimit = 1.5f;
    internal const float LaneWidth = 3.6f / CarSettings.MetersPerBlock;
    internal const float MinimumMergeLaneWidth = LaneWidth * .9875f;
    private const float NarrowHalfWidth = 2 * LaneWidth / 2;
    private const float StandardHalfWidth = 3 * LaneWidth / 2;
    private const float WideHalfWidth = MaxLanes * LaneWidth / 2;
    private const int Road = 3000, Shoulder = 3002;
    private const int TunnelRoad = 3003, TunnelShoulder = 3005;
    private const int StoneWall = 3006, IndustrialWall = 3007, TunnelWall = 3008, PortalWall = 3009;
    private const int Lantern = 3010, Obelisk = 3011, LanternSprite = 3012, ObeliskSprite = 3013;
    private const int Barricade = 3014, RoadCrate = 3015, TunnelBarricade = 3016, TunnelRoadCrate = 3017;
    private const int Bastion = 3020, Spire = 3021, BastionSprite = 3022, SpireSprite = 3023;
    private const int MedianBarrier = 3024, MedianSide = 3025, MedianEnd = 3026;
    private const int PortalLintelWall = 3027, BuildingFacadeWall = 3028, BridgeDeckWall = 3029, MountainRockWall = 3030;
    private const int UnderpassRoad = 3031, UnderpassShoulder = 3032;
    private const int UnderpassBarricade = 3033, UnderpassRoadCrate = 3034;
    private const int BannerSprite = 3040, BannerImperial = 3041;
    private const int TunnelBannerSprite = 3042, WallSconceSprite = 3043;
    private const int TunnelDecorRight = 3044, TunnelDecorLeft = 3045;
    private const int UnderpassDecorRight = 3046, UnderpassDecorLeft = 3047;
    private const int ArchBannerSprite = 3048, ArchBanner = 3049;
    private const int ChevronLeftSprite = 3050, ChevronRightSprite = 3051;
    private const int ChevronLeft = 3052, ChevronRight = 3053;
    private const int StatueEmperorSprite = 3054, StatueEmperor = 3055;
    private const int StatueSaintSprite = 3056, StatueSaint = 3057;
    private const int RoadsideShrineSprite = 3058, RoadsideShrine = 3059;
    private const int SmokestackSprite = 3060, Smokestack = 3061;
    private const int AirshipSprite = 3062, Airship = 3063;
    private const int BrazierSprite = 3064, Brazier = 3065;
    private const int TollKioskSprite = 3066, TollKiosk = 3067;
    private const int TimingPylonSprite = 3068, TimingPylon = 3069;
    private const int GantrySignSprite = 3070;
    private const uint GantrySignLayer = 77;

    private const float BuildingSoffitZ = 1.38f;
    private const float BridgeSoffitZ = 1.70f;
    private const float ArchSoffitZ = 1.92f;

    // At the group seams the two directions share a painted center line. Between seams,
    // the median widens to a barrier, a divided stretch, or the space for both interchange ramps.
    private static readonly float[] MedianWidths = [0, 4, 4, 4, 9, 9, 0, 0, 4, 26, 26, 26, 0];

    private enum District { Boulevard, Tunnel, Industrial }

    internal enum TunnelStyle { Building, Bridge, Mountain }

    private readonly record struct TransitionTunnel(long FirstSection)
    {
        public long EndSection => FirstSection + TransitionTunnelSections;
        public bool Contains(long section) => section >= FirstSection && section < EndSection;
    }

    private readonly record struct SectionScenery(District District, TunnelStyle Style, TransitionTunnel? Transition = null)
    {
        public bool IsCovered(int row) => District == District.Tunnel &&
            (Style != TunnelStyle.Bridge || row is (>= 6 and <= 15) or (>= 30 and <= 39));

        public bool IsPortal(long section, int row)
        {
            if (Transition is { } tunnel)
                return row == 0 && section == tunnel.FirstSection ||
                       row == SectionLength - 1 && section == tunnel.EndSection - 1;
            return District == District.Tunnel && (Style == TunnelStyle.Bridge
                ? row is 6 or 15 or 30 or 39
                : row == 0 || row == SectionLength - 1);
        }
    }

    internal readonly record struct RoadCrossSection(float Center, float NominalHalfWidth, float WidthScale)
    {
        // A row cuts across a bend at an angle. Widen its X span to preserve the width across the road.
        public float HalfWidth => NominalHalfWidth * WidthScale;
        public float LaneSpacing => LaneWidth * WidthScale;

        // The partial lane at a taper is shoulder until there is room for the whole lane.
        public float WidthOfLane(int lane) =>
            Math.Clamp(2 * NominalHalfWidth - (lane - FirstLane) * LaneWidth, 0, LaneWidth);

        public int LaneCount => (int)((2 * NominalHalfWidth + LaneWidth - MinimumMergeLaneWidth) / LaneWidth);

        public float LaneCenter(int lane) =>
            Center - HalfWidth + (lane - FirstLane + .5f) * LaneSpacing;
    }

    private readonly record struct RoadSection(float StartCenter, float EndCenter, float StartHalfWidth, float EndHalfWidth)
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

    private sealed class HighwayRoute(int initialSeed)
    {
        private readonly SortedList<long, int> _forwardSeeds = new() { [0] = initialSeed };
        private readonly SortedList<long, int> _backwardSeeds = new() { [0] = initialSeed };
        private readonly List<TransitionTunnel> _transitionTunnels = [];
        private long _lastForwardSplit;
        private long _lastBackwardSplit;

        public int SeedAt(long section)
        {
            var seeds = section < 0 ? _backwardSeeds : _forwardSeeds;
            var distance = Math.Abs(section);
            for (var index = seeds.Count - 1; index > 0; index--)
                if (seeds.Keys[index] <= distance) return seeds.Values[index];
            return seeds.Values[0];
        }

        public SectionScenery SceneryAt(int seed, long section)
        {
            foreach (var tunnel in _transitionTunnels)
                if (tunnel.Contains(section)) return new(District.Tunnel, TunnelStyle.Mountain, tunnel);

            var district = GetDistrict(seed, section);
            return new(district, district == District.Tunnel ? GetTunnelStyle(seed, section) : default);
        }

        public TransitionTunnel ReserveTransitionTunnel(long firstWindowSection, int direction)
        {
            // Only reserve stretches outside the loaded window, and leave interchanges intact.
            var next = firstWindowSection + direction * TransitionTunnelSections;
            for (var start = next; ; start += direction)
            {
                if (!Enumerable.Range(0, TransitionTunnelSections).All(offset =>
                {
                    var section = start + offset;
                    return section != 0 && GetRampSection(SeedAt(section), section) == null &&
                        !_transitionTunnels.Exists(tunnel => tunnel.Contains(section));
                })) continue;

                var tunnel = new TransitionTunnel(start);
                _transitionTunnels.Add(tunnel);
                return tunnel;
            }
        }

        public void ObserveChoice(Vector2 position, long firstSection, long windowShift)
        {
            var localSection = (long)MathF.Floor(position.Y / SectionLength);
            var section = firstSection + localSection;
            if (section == 0 || Math.Sign(section) != Math.Sign(windowShift)) return;

            var distance = Math.Abs(section);
            ref var lastSplit = ref (section < 0 ? ref _lastBackwardSplit : ref _lastForwardSplit);
            if (distance <= lastSplit || SlotAt(distance) != SplitSlot) return;

            lastSplit = distance;
            var seed = SeedAt(section);
            var fraction = position.Y / SectionLength - localSection;
            var ramp = GetRampSection(seed, section)!.Value.Sample(fraction);
            var opposingRamp = GetOpposingRampSection(seed, section)!.Value.Sample(fraction);
            var takeForwardRamp = MathF.Abs(position.X - ramp.Center) <= ramp.HalfWidth + WallClearance;
            var takeOpposingRamp = MathF.Abs(position.X - opposingRamp.Center) <= opposingRamp.HalfWidth + WallClearance;
            if (takeForwardRamp || takeOpposingRamp)
            {
                // Keep the junction stable and choose the next group beyond the visible road.
                var seeds = section < 0 ? _backwardSeeds : _forwardSeeds;
                var nextGroup = distance + SectionsPerGroup - SplitSlot;
                var choice = takeOpposingRamp ? ~section : section;
                seeds.Add(nextGroup, seed ^ unchecked((int)(Mix(seed, choice) | 1)));
            }
        }
    }

    private readonly HighwayRoute _route;
    private readonly TileMap _map;
    private readonly DayCycleSettings _dayCycle;
    private readonly TextureCatalog _textures;
    private readonly uint _portalLintelMaterial;
    private readonly uint _buildingFacadeMaterial;
    private readonly uint _bridgeDeckMaterial;
    private readonly uint _mountainRockMaterial;
    private readonly List<(long Section, Vector3 Position)> _barricadeBeacons = [];
    private TransitionTunnel? _pendingTransition;
    private double _phaseStartedAt;

    private GeneratedHighway(int seed, HighwayRoute route, TileMap map, DayCycleSettings dayCycle)
    {
        Seed = seed;
        _route = route;
        _map = map;
        _dayCycle = dayCycle;
        _textures = map.FullTextures;
        _portalLintelMaterial = map.GetMaterialIndex(PortalLintelWall);
        _buildingFacadeMaterial = map.GetMaterialIndex(BuildingFacadeWall);
        _bridgeDeckMaterial = map.GetMaterialIndex(BridgeDeckWall);
        _mountainRockMaterial = map.GetMaterialIndex(MountainRockWall);
        RendererMap = PrepareRenderMap(InitialSection);
    }

    public int Seed { get; }
    public long FirstSection { get; private set; } = InitialSection;
    internal HighwayDayPhase DayPhase { get; private set; }
    internal bool ArtificialLightsOn => DayPhase == HighwayDayPhase.Night;
    internal IReadOnlyList<(long Section, Vector3 Position)> BarricadeBeacons => _barricadeBeacons;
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

    internal RoadCrossSection RoadAt(float localY)
    {
        var localSection = (long)MathF.Floor(localY / SectionLength);
        var section = FirstSection + localSection;
        return GetRoadSection(_route.SeedAt(section), section).Sample(localY / SectionLength - localSection);
    }

    internal RoadCrossSection? RampAt(float localY)
    {
        var localSection = (long)MathF.Floor(localY / SectionLength);
        var section = FirstSection + localSection;
        return GetRampSection(_route.SeedAt(section), section)?.Sample(localY / SectionLength - localSection);
    }

    internal RoadCrossSection OpposingRoadAt(float localY)
    {
        var localSection = (long)MathF.Floor(localY / SectionLength);
        var section = FirstSection + localSection;
        return GetOpposingSection(_route.SeedAt(section), section).Sample(localY / SectionLength - localSection);
    }

    internal RoadCrossSection? OpposingRampAt(float localY)
    {
        var localSection = (long)MathF.Floor(localY / SectionLength);
        var section = FirstSection + localSection;
        return GetOpposingRampSection(_route.SeedAt(section), section)?.Sample(localY / SectionLength - localSection);
    }

    internal RoadCrossSection TrafficRoadAt(float y, int direction, bool usesRamp) =>
        direction > 0 ? RoadAt(y) : (usesRamp ? OpposingRampAt(y) : null) ?? OpposingRoadAt(y);

    internal (int Lane, int Row, int ObjectId)? ObstacleAt(long section)
    {
        var seed = _route.SeedAt(section);
        return GetObstacle(seed, section, _route.SceneryAt(seed, section));
    }

    internal TunnelStyle? TunnelStyleAt(long section)
    {
        var seed = _route.SeedAt(section);
        var scenery = _route.SceneryAt(seed, section);
        return scenery.District == District.Tunnel ? scenery.Style : null;
    }

    internal static async Task<GeneratedHighway> LoadAsync(IAssetSource assets, RendererSettings settings, int seed, DayCycleSettings dayCycle,
        CancellationToken cancellationToken)
    {
        const string objectDirectory = "../objects/highway/";
        var route = new HighwayRoute(seed);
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
                [SpireSprite] = objectDirectory + "sprite-capital-spire.json",
                [MedianBarrier] = objectDirectory + "group-median-barrier.json",
                [MedianSide] = objectDirectory + "sprite-median-side.json",
                [MedianEnd] = objectDirectory + "sprite-median-end.json",
                [PortalLintelWall] = objectDirectory + "wall-portal-lintel.json",
                [BuildingFacadeWall] = objectDirectory + "wall-building-facade.json",
                [BridgeDeckWall] = objectDirectory + "wall-bridge-deck.json",
                [MountainRockWall] = objectDirectory + "wall-mountain-rock.json",
                [UnderpassRoad] = objectDirectory + "passage-underpass.json",
                [UnderpassShoulder] = objectDirectory + "passage-underpass-shoulder.json",
                [UnderpassBarricade] = objectDirectory + "wall-underpass-barricade.json",
                [UnderpassRoadCrate] = objectDirectory + "wall-underpass-road-crate.json",
                [BannerSprite] = objectDirectory + "sprite-banner-imperial.json",
                [BannerImperial] = objectDirectory + "group-banner-imperial.json",
                [TunnelBannerSprite] = objectDirectory + "sprite-tunnel-banner-wall.json",
                [WallSconceSprite] = objectDirectory + "sprite-wall-sconce.json",
                [TunnelDecorRight] = objectDirectory + "group-tunnel-decor-right.json",
                [TunnelDecorLeft] = objectDirectory + "group-tunnel-decor-left.json",
                [UnderpassDecorRight] = objectDirectory + "group-underpass-decor-right.json",
                [UnderpassDecorLeft] = objectDirectory + "group-underpass-decor-left.json",
                [ArchBannerSprite] = objectDirectory + "sprite-arch-banner.json",
                [ArchBanner] = objectDirectory + "group-arch-banner.json",
                [ChevronLeftSprite] = objectDirectory + "sprite-chevron-left.json",
                [ChevronRightSprite] = objectDirectory + "sprite-chevron-right.json",
                [ChevronLeft] = objectDirectory + "group-chevron-left.json",
                [ChevronRight] = objectDirectory + "group-chevron-right.json",
                [StatueEmperorSprite] = objectDirectory + "sprite-statue-emperor.json",
                [StatueEmperor] = objectDirectory + "group-statue-emperor.json",
                [StatueSaintSprite] = objectDirectory + "sprite-statue-saint.json",
                [StatueSaint] = objectDirectory + "group-statue-saint.json",
                [RoadsideShrineSprite] = objectDirectory + "sprite-roadside-shrine.json",
                [RoadsideShrine] = objectDirectory + "group-roadside-shrine.json",
                [SmokestackSprite] = objectDirectory + "sprite-smokestack.json",
                [Smokestack] = objectDirectory + "group-smokestack.json",
                [AirshipSprite] = objectDirectory + "sprite-airship.json",
                [Airship] = objectDirectory + "group-airship.json",
                [BrazierSprite] = objectDirectory + "sprite-brazier.json",
                [Brazier] = objectDirectory + "group-brazier.json",
                [TollKioskSprite] = objectDirectory + "sprite-toll-kiosk.json",
                [TollKiosk] = objectDirectory + "group-toll-kiosk.json",
                [TimingPylonSprite] = objectDirectory + "sprite-timing-pylon.json",
                [TimingPylon] = objectDirectory + "group-timing-pylon.json",
                [GantrySignSprite] = objectDirectory + "sprite-gantry-sign.json"
            },
            WorldMap = BuildWindow(route, InitialSection),
            Sky = HighwayDaylight.For(HighwayDayPhase.Evening).Sky,
            Music = new() { Tracks = ["music/alex-morgan-phonk-aggressive-drift-night-573644.mp3"] }
        };
        // Load objects for later windows as well. The opening window uses every texture, including both obstacle styles.
        var palette = definition with { WorldMap = [definition.Objects.Keys.ToArray()] };
        var objects = await MapObjectLoader.LoadAsync(assets, "maps/generated-highway.json", palette, cancellationToken);
        dayCycle.Validate();
        var highway = new GeneratedHighway(seed, route, new TileMap(definition, objects, settings.MaxMapWidth, settings.MaxMapHeight), dayCycle);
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
        _map.ReplaceMap(BuildWindow(_route, nextSection));
        RendererMap = PrepareRenderMap(nextSection);
        FirstSection = nextSection;
        position.Y -= count * SectionLength;
        return true;
    }

    internal bool UpdateDayCycle(double drivingSeconds, float travelY)
    {
        if (DayPhase == HighwayDayPhase.Night || _dayCycle.TimeScale == 0) return false;
        var duration = DayPhase == HighwayDayPhase.Evening ? _dayCycle.EveningSeconds : _dayCycle.DuskSeconds;
        if (_pendingTransition == null && (drivingSeconds - _phaseStartedAt) * _dayCycle.TimeScale >= duration)
            _pendingTransition = _route.ReserveTransitionTunnel(FirstSection, travelY < 0 ? -1 : 1);

        // Both portals are outside the loaded map at the swap, even with a wide or rear-facing camera.
        return _pendingTransition is { } tunnel && tunnel.FirstSection == FirstSection;
    }

    internal void TryCompleteDayTransition(double drivingSeconds, Vector2 player, Vector2 camera)
    {
        if (_pendingTransition is not { } tunnel || tunnel.FirstSection != FirstSection ||
            !RendererMap.IsCellCovered((int)MathF.Floor(player.X), (int)MathF.Floor(player.Y)) ||
            !RendererMap.IsCellCovered((int)MathF.Floor(camera.X), (int)MathF.Floor(camera.Y))) return;

        DayPhase = DayPhase == HighwayDayPhase.Evening ? HighwayDayPhase.Dusk : HighwayDayPhase.Night;
        _phaseStartedAt = drivingSeconds;
        _pendingTransition = null;
        RendererMap = PrepareRenderMap(FirstSection);
    }

    private RenderMap PrepareRenderMap(long firstSection)
    {
        var samples = new Vector2[WindowLength + 1];
        var ramps = new Vector2[samples.Length];
        var opposing = new Vector2[samples.Length];
        var opposingRamps = new Vector2[samples.Length];
        for (var y = 0; y < samples.Length; y++)
        {
            var section = firstSection + y / SectionLength;
            var seed = _route.SeedAt(section);
            var fraction = (y % SectionLength) / (float)SectionLength;
            var road = GetRoadSection(seed, section).Sample(fraction);
            samples[y] = new(road.Center, road.NominalHalfWidth);
            var other = GetOpposingSection(seed, section).Sample(fraction);
            opposing[y] = new(other.Center, other.NominalHalfWidth);
            if (GetRampSection(seed, section)?.Sample(fraction) is { } ramp)
                ramps[y] = new(ramp.Center, ramp.NominalHalfWidth);
            if (GetOpposingRampSection(seed, section)?.Sample(fraction) is { } otherRamp)
                opposingRamps[y] = new(otherRamp.Center, otherRamp.NominalHalfWidth);
        }
        var daylight = HighwayDaylight.For(DayPhase);
        var sealedTunnel = _route.SceneryAt(_route.SeedAt(firstSection), firstSection).Transition is { } tunnel &&
            tunnel.FirstSection == firstSection;
        var lights = ArtificialLightsOn ? BuildWindowLights(firstSection) : [];
        var upperCells = BuildUpperCells(firstSection);
        var sprites = _map.RendererMap.Sprites.Concat(BuildGantrySigns(firstSection, samples, opposing));
        if (!ArtificialLightsOn) sprites = sprites.Select(sprite => sprite with { Emissive = 0 });
        return _map.RendererMap with
        {
            Textures = _textures,
            Sprites = Array.AsReadOnly(sprites.ToArray()),
            UpperCells = Array.AsReadOnly(upperCells),
            Sky = daylight.Sky,
            FogColor = sealedTunnel ? new(.105f, .108f, .115f) : daylight.Fog,
            Lighting = sealedTunnel ? daylight.Lighting with { SkyBrightness = 0 } : daylight.Lighting,
            Lights = Array.AsReadOnly(lights),
            RoadMarkings = Array.AsReadOnly(samples),
            RampMarkings = Array.AsReadOnly(ramps),
            OpposingRoadMarkings = Array.AsReadOnly(opposing),
            OpposingRampMarkings = Array.AsReadOnly(opposingRamps),
            RoadLaneWidth = LaneWidth
        };
    }

    private IEnumerable<Sprite> BuildGantrySigns(long firstSection, Vector2[] road, Vector2[] opposing)
    {
        for (var offset = 0; offset < WindowLength; offset += SectionLength)
        {
            var section = firstSection + offset / SectionLength;
            var seed = _route.SeedAt(section);
            if (GetRampSection(seed, section) != null ||
                !HasBoulevardArch(_route.SceneryAt(seed, section).District, section, Mix(seed, section))) continue;

            var front = offset + ArchFrontRow(section);
            var rear = front + 2;
            yield return GantrySign(road[front].X, front - .04f);
            yield return GantrySign(opposing[rear].X, rear + .04f);
        }
    }

    private static Sprite GantrySign(float x, float y) => new(new(x, y), GantrySignLayer, 0)
    {
        Kind = SpriteKind.PlaneNormalY | SpriteKind.FixedPlane,
        Scale = new(2.65f, .88f),
        Elevation = ArchSoffitZ + .10f,
        Emissive = .78f
    };

    private UpperCell[] BuildUpperCells(long firstSection)
    {
        var upper = new UpperCell[WindowWidth * WindowLength];
        var cells = _map.WorldMap;
        for (var offset = 0; offset < WindowLength; offset += SectionLength)
        {
            var section = firstSection + offset / SectionLength;
            var seed = _route.SeedAt(section);
            var scenery = _route.SceneryAt(seed, section);
            var (district, style, transition) = scenery;
            var decoration = Mix(seed, section);
            var hasArch = GetRampSection(seed, section) == null && HasBoulevardArch(district, section, decoration);
            if (district != District.Tunnel && !hasArch) continue;

            var roadSection = GetRoadSection(seed, section);
            var opposingSection = GetOpposingSection(seed, section);
            for (var row = 0; row < SectionLength; row++)
            {
                var y = offset + row;
                if (y <= 0 || y >= WindowLength - 1) continue;
                var isArch = hasArch && IsArchRow(section, row);
                if (!isArch && !scenery.IsCovered(row)) continue;

                var fraction = (row + .5f) / SectionLength;
                var road = roadSection.Sample(fraction);
                var opposing = opposingSection.Sample(fraction);
                var (_, right) = RoadTiles(road);
                var (opposingLeft, _) = RoadTiles(opposing);
                var outerRight = road.Center + road.HalfWidth;
                var outerLeft = opposing.Center - opposing.HalfWidth;
                right = Math.Max(EdgeTile(outerRight + OuterShoulder), (int)MathF.Ceiling(outerRight + PillarClearance));
                opposingLeft = Math.Min(EdgeTile(outerLeft - OuterShoulder),
                    (int)MathF.Floor(outerLeft - PillarClearance) - 1);

                var rowBase = y * WindowWidth;
                if (isArch)
                {
                    for (var x = 1; x < WindowWidth - 1; x++)
                    {
                        var outsideDist = x < opposingLeft ? opposingLeft - x : x > right ? x - right : 0;
                        if (outsideDist > 3) continue;
                        var isSupportWall = cells[x][y] is TunnelWall or PortalWall or StoneWall or IndustrialWall;
                        var idx = rowBase + x;
                        upper[idx] = outsideDist == 0
                            ? (isSupportWall
                                ? new(1f, 5.25f, _portalLintelMaterial, 0f)
                                : new(ArchSoffitZ, 4.55f, _bridgeDeckMaterial, 0f))
                            : new(1f, outsideDist <= 2 ? 8.4f : 5.85f, _portalLintelMaterial, 0f);
                    }
                    continue;
                }

                var distFromEnd = Math.Min(row, SectionLength - 1 - row);
                var midX = (opposingLeft + right) * 0.5f;
                for (var x = 1; x < WindowWidth - 1; x++)
                {
                    var outsideDist = x < opposingLeft ? opposingLeft - x : x > right ? x - right : 0;
                    var isSupportWall = cells[x][y] is TunnelWall or PortalWall or StoneWall or IndustrialWall;
                    var idx = rowBase + x;
                    switch (style)
                    {
                        case TunnelStyle.Building:
                        {
                            if (outsideDist > 16) break;
                            if (outsideDist == 0)
                            {
                                var bottomZ = isSupportWall ? 1f : BuildingSoffitZ;
                                if (distFromEnd == 0)
                                    upper[idx] = new(bottomZ, 2.68f, _portalLintelMaterial, 0f);
                                else if (distFromEnd <= 4)
                                    upper[idx] = new(bottomZ, 5.2f, _buildingFacadeMaterial, 1.65f);
                                else if (distFromEnd <= 11)
                                    upper[idx] = new(bottomZ, 7.2f, _buildingFacadeMaterial, 1.65f);
                                else
                                {
                                    var domePeak = distFromEnd >= 16 && MathF.Abs(x - midX) <= 6.5f ? 12.2f : 9.8f;
                                    upper[idx] = new(bottomZ, domePeak, _buildingFacadeMaterial, 1.65f);
                                }
                            }
                            else if (distFromEnd == 0 && outsideDist <= 2)
                            {
                                upper[idx] = new(1f, 3.65f, _portalLintelMaterial, 0f);
                            }
                            else if (distFromEnd <= 4 && outsideDist <= 5)
                            {
                                upper[idx] = new(1f, 7.4f, _buildingFacadeMaterial, 1.65f);
                            }
                            else if (outsideDist <= 6)
                            {
                                upper[idx] = new(1f, 6.4f, _buildingFacadeMaterial, 1.65f);
                            }
                            else
                            {
                                var wingTop = distFromEnd <= 4 ? 3.9f : 4.8f;
                                upper[idx] = new(1f, wingTop, _buildingFacadeMaterial, 1.65f);
                            }
                            break;
                        }
                        case TunnelStyle.Bridge:
                        {
                            if (outsideDist == 0)
                            {
                                upper[idx] = isSupportWall
                                    ? new(1f, 3.40f, _portalLintelMaterial, 0f)
                                    : new(BridgeSoffitZ, 3.05f, _bridgeDeckMaterial, 0f);
                            }
                            else if (outsideDist <= 3)
                            {
                                upper[idx] = new(1f, 3.85f, _portalLintelMaterial, 0f);
                            }
                            else
                            {
                                var isViaductPier = (outsideDist - 4) % 8 is 6 or 7;
                                upper[idx] = isViaductPier
                                    ? new(1f, 3.70f, _portalLintelMaterial, 0f)
                                    : new(BridgeSoffitZ, 3.05f, _bridgeDeckMaterial, 0f);
                            }
                            break;
                        }
                        case TunnelStyle.Mountain:
                        {
                            if (transition != null && !scenery.IsPortal(section, row))
                            {
                                upper[idx] = new(1f, outsideDist <= 4 ? 4.2f : 5.6f, _mountainRockMaterial, 3.6f);
                            }
                            else if (scenery.IsPortal(section, row))
                            {
                                if (outsideDist == 0)
                                    upper[idx] = new(1f, 2.28f, _portalLintelMaterial, 0f);
                                else if (outsideDist <= 2)
                                    upper[idx] = new(1f, 2.90f, _portalLintelMaterial, 0f);
                                else
                                    upper[idx] = new(1f, MountainHeight(seed, section, row, x, outsideDist, isPortalEdge: true),
                                        _mountainRockMaterial, 3.6f);
                            }
                            else
                            {
                                upper[idx] = new(1f, MountainHeight(seed, section, row, x, outsideDist, isPortalEdge: false),
                                    _mountainRockMaterial, 3.6f);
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

    private Light[] BuildWindowLights(long firstSection)
    {
        var lights = new List<Light>();
        _barricadeBeacons.Clear();
        var cells = _map.WorldMap;
        for (var offset = 0; offset < WindowLength; offset += SectionLength)
        {
            var section = firstSection + offset / SectionLength;
            var seed = _route.SeedAt(section);
            var scenery = _route.SceneryAt(seed, section);
            var (district, tunnelStyle, _) = scenery;
            var decoration = Mix(seed, section);
            var hasArch = GetRampSection(seed, section) == null && HasBoulevardArch(district, section, decoration);
            var roadSection = GetRoadSection(seed, section);
            var opposingSection = GetOpposingSection(seed, section);
            for (var row = 0; row < SectionLength; row++)
            {
                var y = offset + row;
                if (y <= 0 || y >= WindowLength - 1) continue;
                var fraction = (row + 0.5f) / SectionLength;
                var road = roadSection.Sample(fraction);
                var opposing = opposingSection.Sample(fraction);
                var midpointX = (road.Center + opposing.Center) * 0.5f;

                for (var x = 1; x < WindowWidth - 1; x++)
                {
                    var id = cells[x][y];
                    if (id == Lantern)
                    {
                        var inwardX = x + 0.5f > midpointX ? -0.32f : 0.32f;
                        lights.Add(Light.Spot(
                            position: new(x + 0.5f, y + 0.5f, 2.35f),
                            direction: new(inwardX, 0f, -1f),
                            color: new(1.0f, 0.77f, 0.48f),
                            intensity: 1.02f,
                            range: 11.5f,
                            innerConeDegrees: 28f,
                            outerConeDegrees: 58f,
                            castShadows: false,
                            falloffRadius: 1.8f));
                    }
                    else if (id == RoadsideShrine)
                    {
                        lights.Add(Light.Point(
                            position: new(x + 0.5f, y + 0.5f, 2.35f),
                            color: new(1.0f, 0.70f, 0.28f),
                            intensity: 1.15f,
                            range: 14f,
                            castShadows: false,
                            falloffRadius: 1.8f));
                    }
                    else if (id == Brazier)
                    {
                        lights.Add(Light.Point(
                            position: new(x + 0.5f, y + 0.5f, 1.45f),
                            color: new(1.0f, 0.48f, 0.14f),
                            intensity: 1.18f,
                            range: 12f,
                            castShadows: false,
                            falloffRadius: 1.5f));
                    }
                    else if (id is Barricade or TunnelBarricade or UnderpassBarricade)
                    {
                        _barricadeBeacons.Add((section, new(x + 0.5f, y + 0.5f, 1.06f)));
                    }
                }

                if (hasArch && row == ArchFrontRow(section))
                {
                    var archLightColor = new Vector3(0.98f, 0.84f, 0.66f);
                    var archZ = ArchSoffitZ - 0.08f;
                    lights.Add(Light.Area(
                        position: new(road.Center, y + 0.9f, archZ),
                        normal: new(0f, 0f, -1f),
                        size: new(MathF.Max(2.2f, road.HalfWidth * 1.4f), 1.6f),
                        color: archLightColor,
                        intensity: 0.82f,
                        range: 13f,
                        right: Vector3.UnitX,
                        twoSided: true,
                        castShadows: false,
                        falloffRadius: 2.2f));
                    lights.Add(Light.Area(
                        position: new(opposing.Center, y + 0.9f, archZ),
                        normal: new(0f, 0f, -1f),
                        size: new(MathF.Max(1.8f, opposing.HalfWidth * 1.4f), 1.6f),
                        color: archLightColor,
                        intensity: 0.76f,
                        range: 12f,
                        right: Vector3.UnitX,
                        twoSided: true,
                        castShadows: false,
                        falloffRadius: 2.2f));
                }

                if (scenery.IsCovered(row))
                {
                    var ceilingZ = tunnelStyle switch
                    {
                        TunnelStyle.Bridge => BridgeSoffitZ,
                        TunnelStyle.Building => BuildingSoffitZ,
                        _ => 1f
                    };
                    if (IsTunnelDecorRow(tunnelStyle, row))
                    {
                        var sconceZ = tunnelStyle == TunnelStyle.Mountain ? 0.58f : 0.68f;
                        var sconceColor = new Vector3(1.0f, 0.74f, 0.43f);
                        for (var x = 1; x < WindowWidth - 1; x++)
                        {
                            var open = cells[x][y] is TunnelRoad or TunnelShoulder or UnderpassRoad or UnderpassShoulder
                                or TunnelDecorRight or TunnelDecorLeft or UnderpassDecorRight or UnderpassDecorLeft;
                            if (!open) continue;
                            if (cells[x + 1][y] is TunnelWall or PortalWall)
                                lights.Add(Light.Point(new(x + 0.72f, y + 0.5f, sconceZ), sconceColor, 0.98f, 8.5f, castShadows: false, falloffRadius: 1.25f));
                            if (cells[x - 1][y] is TunnelWall or PortalWall)
                                lights.Add(Light.Point(new(x + 0.28f, y + 0.5f, sconceZ), sconceColor, 0.98f, 8.5f, castShadows: false, falloffRadius: 1.25f));
                        }
                    }

                    var stripRow = tunnelStyle == TunnelStyle.Bridge
                        ? row is 10 or 34
                        : row % 12 == 6;
                    if (stripRow)
                    {
                        var stripColor = tunnelStyle == TunnelStyle.Mountain
                            ? new Vector3(1.0f, 0.88f, 0.68f)
                            : new Vector3(0.51f, 0.84f, 1.0f);
                        var stripLength = tunnelStyle == TunnelStyle.Bridge ? 2.2f : 1.0f;
                        var stripZ = ceilingZ - 0.08f;
                        lights.Add(Light.Area(
                            position: new(road.Center, y + 0.5f, stripZ),
                            normal: new(0f, 0f, -1f),
                            size: new(MathF.Max(2.2f, road.HalfWidth * 1.4f), stripLength),
                            color: stripColor,
                            intensity: 1.05f,
                            range: 12f,
                            right: Vector3.UnitX,
                            twoSided: true,
                            castShadows: false,
                            falloffRadius: 2.2f));
                        lights.Add(Light.Area(
                            position: new(opposing.Center, y + 0.5f, stripZ),
                            normal: new(0f, 0f, -1f),
                            size: new(MathF.Max(1.8f, opposing.HalfWidth * 1.4f), stripLength),
                            color: stripColor,
                            intensity: 0.95f,
                            range: 11f,
                            right: Vector3.UnitX,
                            twoSided: true,
                            castShadows: false,
                            falloffRadius: 2.2f));
                    }
                }
            }
        }
        return lights.ToArray();
    }

    private static int[][] BuildWindow(HighwayRoute route, long firstSection)
    {
        var cells = new int[WindowWidth][];
        for (var x = 0; x < WindowWidth; x++) cells[x] = new int[WindowLength];

        for (var offset = 0; offset < WindowLength; offset += SectionLength)
        {
            var section = firstSection + offset / SectionLength;
            var seed = route.SeedAt(section);
            var scenery = route.SceneryAt(seed, section);
            var (district, tunnelStyle, _) = scenery;
            var roadSection = GetRoadSection(seed, section);
            var rampSection = GetRampSection(seed, section);
            var opposingSection = GetOpposingSection(seed, section);
            var opposingRampSection = GetOpposingRampSection(seed, section);
            var obstacle = GetObstacle(seed, section, scenery);
            var decoration = Mix(seed, section);
            var hasArch = rampSection == null && HasBoulevardArch(district, section, decoration);
            var archFrontRow = ArchFrontRow(section);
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
                var road = roadSection.Sample(fraction);
                var ramp = rampSection?.Sample(fraction);
                var opposing = opposingSection.Sample(fraction);
                var opposingRamp = opposingRampSection?.Sample(fraction);
                // The coarse wall grid needs a shoulder between its steps and the painted road edge.
                var (left, right) = RoadTiles(road);
                var (rampLeft, rampRight) = RoadTiles(ramp);
                var (opposingLeft, opposingRight) = RoadTiles(opposing);
                var (opposingRampLeft, opposingRampRight) = RoadTiles(opposingRamp);
                var outerRight = road.Center + road.HalfWidth;
                var outerLeft = opposing.Center - opposing.HalfWidth;
                if (ramp == null)
                {
                    // Reserve a full shoulder cell for props outside the interchange.
                    right = Math.Max(EdgeTile(outerRight + OuterShoulder), (int)MathF.Ceiling(outerRight + PillarClearance));
                    opposingLeft = Math.Min(EdgeTile(outerLeft - OuterShoulder),
                        (int)MathF.Floor(outerLeft - PillarClearance) - 1);
                }
                var landmarkX = landmarkSide < 0 ? opposingLeft - 5 : right + 5;
                var oppositeLandmarkX = landmarkSide < 0 ? right + 5 : opposingLeft - 5;
                var smokestackX = landmarkSide < 0 ? right + 6 : opposingLeft - 6;
                var shrineX = shrineSide < 0 ? opposingLeft - 2 : right + 2;
                var airshipX = airshipSide < 0 ? opposingLeft - 10 : right + 10;
                var mainEdge = road.Center - road.HalfWidth;
                var opposingEdge = opposing.Center + opposing.HalfWidth;
                var medianWidth = mainEdge - opposingEdge;
                var medianTile = (int)MathF.Floor((mainEdge + opposingEdge) / 2);
                var covered = scenery.IsCovered(row);
                var isArch = hasArch && IsArchRow(section, row);
                var elevated = covered && tunnelStyle != TunnelStyle.Mountain;
                var roadId = covered ? (elevated ? UnderpassRoad : TunnelRoad) : isArch ? UnderpassRoad : Road;
                var shoulderId = covered ? (elevated ? UnderpassShoulder : TunnelShoulder) : isArch ? UnderpassShoulder : Shoulder;
                var pillar = district == District.Boulevard && row is 10 or 34 ? Obelisk
                    : row % 12 == 3 + lanternOffset ? Lantern : 0;
                var portal = scenery.IsPortal(section, row);
                var wall = covered ? (portal ? PortalWall : TunnelWall)
                    : isArch ? PortalWall
                    : district == District.Industrial ? IndustrialWall : StoneWall;
                var isCurve = !covered && !isArch && ramp == null && MathF.Abs(roadSection.EndCenter - roadSection.StartCenter) > 4f;
                var curveRight = roadSection.EndCenter > roadSection.StartCenter;
                var isBrazierRow = hasArch && (section == 0 ? row == 43 : row is 18 or 21) ||
                    district == District.Tunnel && tunnelStyle == TunnelStyle.Bridge && row is 4 or 17 or 28 or 41;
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
                        if (covered && !portal && IsTunnelDecorRow(tunnelStyle, row))
                        {
                            cells[x][y] = x == right
                                ? (elevated ? UnderpassDecorRight : TunnelDecorRight)
                                : (elevated ? UnderpassDecorLeft : TunnelDecorLeft);
                            continue;
                        }
                        if (!covered && !isArch)
                        {
                            if (district == District.Boulevard && row == 21 && x == right)
                            {
                                cells[x][y] = TollKiosk;
                                continue;
                            }
                            if (district is District.Boulevard or District.Industrial && row == 31)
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
                        if (district == District.Boulevard && row == 26 && x == shrineX)
                        {
                            cells[x][y] = RoadsideShrine;
                            continue;
                        }
                        if (district is District.Boulevard or District.Industrial &&
                            row is 6 or 18 or 30 or 42 && (x == opposingLeft - 2 || x == right + 2))
                        {
                            cells[x][y] = BannerImperial;
                            continue;
                        }
                        if (district == District.Boulevard)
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
                        else if (district == District.Industrial)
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
                        if (district is District.Boulevard or District.Industrial &&
                            (section == 0 || (decoration & 3) == 0) &&
                            row == airshipRow && x == airshipX && x > 2 && x < WindowWidth - 3)
                        {
                            cells[x][y] = Airship;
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

    private static (int Left, int Right) RoadTiles(RoadCrossSection? road) => road is { } band
        ? (EdgeTile(band.Center - band.HalfWidth - WallClearance), EdgeTile(band.Center + band.HalfWidth + WallClearance))
        : (WindowWidth, -1);

    private static int EdgeTile(float x) => (int)MathF.Round(x - .5f);

    private static RoadSection GetRoadSection(int seed, long section)
    {
        const float center = RoadCenter;
        if (section < 0) return GetRoadSection(seed, -section).Reversed();
        if (section == 0 || SlotAt(section) >= ExitSlot)
            return new(center, center, StandardHalfWidth, StandardHalfWidth);

        var group = (section - 1) / SectionsPerGroup;
        var choice = Mix(seed, ~group);
        var shift = 22 + 3 * (int)((choice >> 1) % 3);
        var side = center + ((choice & 1) == 0 ? shift : -shift);
        return SlotAt(section) switch
        {
            0 => FromGuide(center, side, StandardHalfWidth, StandardHalfWidth),
            1 => FromGuide(side, side, StandardHalfWidth, StandardHalfWidth),
            2 => FromGuide(side, side, StandardHalfWidth, NarrowHalfWidth),
            3 => FromGuide(side, side, NarrowHalfWidth, NarrowHalfWidth),
            4 => FromGuide(side, center, NarrowHalfWidth, NarrowHalfWidth),
            5 => FromGuide(center, center, NarrowHalfWidth, WideHalfWidth),
            6 => FromGuide(center, center, WideHalfWidth, WideHalfWidth),
            _ => FromGuide(center, center, WideHalfWidth, StandardHalfWidth)
        };

        // Grow or shrink the paved shoulder on the right without moving the existing lanes.
        static RoadSection FromGuide(float start, float end, float startWidth, float endWidth) =>
            new(start + startWidth - StandardHalfWidth, end + endWidth - StandardHalfWidth, startWidth, endWidth);
    }

    private static long SlotAt(long section) => (section - 1) % SectionsPerGroup;

    private static RoadSection? GetRampSection(int seed, long section)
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

    private static RoadSection GetOpposingSection(int seed, long section)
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

    private static RoadSection? GetOpposingRampSection(int seed, long section)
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

    private static (int Lane, int Row, int ObjectId)? GetObstacle(int seed, long section, SectionScenery scenery)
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
        var road = GetRoadSection(seed, section).Sample(.5f);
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

    private static District GetDistrict(int seed, long section)
    {
        var slot = section % 3;
        if (section <= 0 || slot == 0 || SlotAt(section) >= ExitSlot) return District.Boulevard;
        var tunnelSlot = (Mix(seed, section / 3) & 1) == 0 ? 1 : 2;
        return slot == tunnelSlot ? District.Tunnel : District.Industrial;
    }

    private static TunnelStyle GetTunnelStyle(int seed, long section)
    {
        // Each 12-section cycle contains 3 tunnel sections (3-section groups 0, 1, 2 mod 4).
        // Permute the 3 archetypes per seed and cycle so every drive showcases buildings, bridges, and mountains.
        var group = section / 3;
        var cycle = group / 4;
        var indexInCycle = (int)(((group % 4) + 4) % 4);
        var start = (int)(Mix(seed, cycle ^ 0x517cc1b7L) % 3);
        return (TunnelStyle)((start + indexInCycle) % 3);
    }

    private static bool HasBoulevardArch(District district, long section, ulong decoration) =>
        district == District.Boulevard &&
        (section == 0 || section > 0 && SlotAt(section) < ExitSlot && (decoration & 1) == 0);

    private static int ArchFrontRow(long section) => section == 0 ? 44 : 19;

    private static bool IsArchRow(long section, int row) =>
        section == 0 ? row is 44 or 45 : row is 19 or 20;

    private static bool IsTunnelDecorRow(TunnelStyle style, int row) =>
        style == TunnelStyle.Bridge ? row is 8 or 13 or 32 or 37 : row % 6 == 3;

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
