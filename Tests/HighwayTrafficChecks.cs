using System.Numerics;
using RaceImperialis.Game;
using RaceImperialis.Game.Player;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Input;
using WolfSlop.Engine.Physics;

internal static class HighwayTrafficChecks
{
    private const float FrameTime = 1000f / 60;

    private readonly record struct TrafficPose(int Id, Vector2 Position, Vector2 Direction, float Speed,
        float CruiseSpeed, int Lane, int TargetLane, bool Braking);

    public static async Task<int> RunAsync(string root)
    {
        var count = 0;
        void Check(bool value, string message)
        {
            count++;
            if (!value) throw new Exception(message);
        }

        var assets = new DirectoryAssetSource(Path.Combine(root, "RaceImperialis", "Content"));
        var graphics = (await assets.ReadJsonAsync<RendererSettings>("graphics-settings.json"))!;
        var gameplay = (await assets.ReadJsonAsync<GameplaySettings>("gameplay-settings.json"))!;
        var loader = new GameSceneLoader(assets, graphics, gameplay);
        const int seed = 1942;
        var trafficCapacity = 2 * gameplay.Traffic.VehiclesPerDirection;

        async Task<GameScene> LoadScene(int highwaySeed, IKeyboardInput? keyboard = null)
        {
            var loaded = await loader.LoadHighwayAsync(highwaySeed);
            return new GameScene(loaded.Map, loaded.Character, keyboard ?? new FakeKeyboard(), new FakeMouse(), graphics, gameplay);
        }

        using var scene = await LoadScene(seed);
        using var replay = await LoadScene(seed);
        using var differentSeed = await LoadScene(seed + 1);
        var highway = (GeneratedHighway)scene.Map;
        var initial = Capture(scene);
        var approaching = scene.Traffic!.Vehicles.Where(vehicle => vehicle.Driver.DirectionSign < 0).ToArray();
        Check(approaching.Length >= 2 && approaching.All(vehicle => vehicle.Car.Transform.Rotation.Y < 0 &&
                vehicle.Car.Controller.Velocity.Y < 0 &&
                vehicle.Car.Transform.Position.X < highway.RoadAt(vehicle.Car.Transform.Position.Y).Center),
            "Oncoming traffic did not spawn facing and moving toward the player on the opposing carriageway.");
        Check(initial.Length >= 2 && initial.Length <= trafficCapacity &&
                initial.All(pose => pose.Position.Y > scene.PlayerPose.Position.Y),
            "The highway did not start with a bounded group of vehicles ahead of the player.");
        Check(initial.SequenceEqual(Capture(replay)) && !initial.SequenceEqual(Capture(differentSeed)),
            "Traffic spawn positions or driving profiles did not follow the highway seed.");

        var slowerTraffic = gameplay with { Traffic = new() { VehiclesPerDirection = 1, MinimumCruiseKph = 45, MaximumCruiseKph = 45 } };
        var tuned = await new GameSceneLoader(assets, graphics, slowerTraffic).LoadHighwayAsync(seed);
        using var sparse = new GameScene(tuned.Map, tuned.Character, new FakeKeyboard(), new FakeMouse(), graphics, slowerTraffic);
        Check(sparse.Traffic!.Vehicles.Count == 2 && sparse.Traffic.Vehicles.All(vehicle =>
                MathF.Abs(vehicle.Driver.CruiseSpeed * GameplaySettings.KilometersPerHourPerBlockPerSecond - 45) < .001f),
            "Traffic did not use the configured density and cruise speeds.");

        var palette = scene.Character.AddTextures(highway.RendererMap.Textures);
        var firstFrame = scene.CaptureFrame();
        string[] trafficTextures =
        [
            "textures/highway/car/peasant-car-atlas.png",
            "textures/highway/car/peasant-sedan-atlas.png",
            "textures/highway/car/peasant-hatchback-atlas.png"
        ];
        Check(firstFrame.Traffic.Count == initial.Length &&
                firstFrame.Traffic.Select(sprite => palette.Layers[sprite.TextureLayer]).ToHashSet()
                    .SetEquals(new[] { trafficTextures[1], trafficTextures[2] }) &&
                trafficTextures.All(texture => File.Exists(Path.Combine(root, "RaceImperialis", "Content", texture))) &&
                firstFrame.Traffic.All(sprite => sprite.Atlas is { Directions: 16, Frames.Length: 16 } atlas &&
                    Enumerable.Range(0, atlas.Directions).All(view => palette.Layers.TryGetValue(sprite.TextureLayer + (uint)view, out var path) &&
                        path == palette.Layers[sprite.TextureLayer]) &&
                    Enumerable.Range(0, atlas.Directions).All(view =>
                    {
                        var frame = atlas.Frames[view];
                        var expectedAspect = (float)frame.Width / frame.Height;
                        var renderedAspect = sprite.ViewWidth(view) / sprite.Scale.Y;
                        return MathF.Abs(renderedAspect - expectedAspect) < 0.001f;
                    })),
            "Residential traffic should use sedans and hatchbacks with undistorted 16-view sprites.");
        var trafficAppearance = (HighwayCarAppearance)scene.Character;
        foreach (var vehicle in scene.Traffic.Vehicles.Take(3))
        {
            var pose = vehicle.Car.Transform;
            trafficAppearance.CreateTrafficSprite(vehicle, pose.Position + 6 * pose.Rotation, true, out var front);
            trafficAppearance.CreateTrafficSprite(vehicle, pose.Position - 6 * pose.Rotation, true, out var rear);
            Check(front is { Emissive: 1f } && rear is { Emissive: > 0 and < 1 } &&
                  front.Value.TextureLayer == rear.Value.TextureLayer,
                "Traffic should show bright headlamp lenses from the front and dim rear position lights from behind.");
        }
        replay.Character.AddTextures(replay.Map.RendererMap.Textures);
        Check(firstFrame.Traffic.Select(sprite => sprite.TextureLayer).SequenceEqual(
                replay.CaptureFrame().Traffic.Select(sprite => sprite.TextureLayer)),
            "Restarting the same highway changed the traffic body styles.");

        // Verify the player also uses 16 undistorted views and that cars can have different view counts.
        var playerSprite = scene.Character.CreateSprite(scene.Player, scene.PlayerPose.Position - Vector2.UnitY * 2f);
        Check(playerSprite.Atlas is { Directions: 16, Frames.Length: 16 } playerAtlas &&
                Enumerable.Range(0, playerAtlas.Directions).All(view =>
                {
                    var frame = playerAtlas.Frames[view];
                    var expectedAspect = (float)frame.Width / frame.Height;
                    var renderedAspect = playerSprite.ViewWidth(view) / playerSprite.Scale.Y;
                    return MathF.Abs(renderedAspect - expectedAspect) < 0.001f;
                }),
            "The player car sprite did not expose 16 directional views with preserved natural aspect ratios.");

        scene.Player.Camera.ThirdPerson = true;
        var level = scene.CaptureFrame();
        scene.Player.Look.Update(0, new(0, 400), scene.Player.Settings);
        var elevated = scene.CaptureFrame();
        scene.Player.Look.Reset();
        scene.Player.Camera.ThirdPerson = false;
        Check(level.Character is { } low &&
                elevated.Character is { Atlas: { Directions: 16, Frames.Length: 16 } } high &&
                low.TextureLayer == playerSprite.TextureLayer &&
                palette.Layers[high.TextureLayer] == "textures/highway/car/capital-car-elevated-atlas.png" &&
                MathF.Abs(low.ViewScale(level.Position).X - scene.Player.Settings.Width) < .001f &&
                MathF.Abs(high.ViewScale(elevated.Position).X - scene.Player.Settings.Width) < .001f &&
                low.AtlasOrigin == scene.PlayerPose.Position && high.AtlasOrigin == scene.PlayerPose.Position &&
                Vector2.DistanceSquared(low.Position, level.Position) <
                    Vector2.DistanceSquared(scene.PlayerPose.Position, level.Position) &&
                MathF.Abs((low.Elevation - low.Scale.Y / 2) - (high.Elevation - high.Scale.Y / 2)) < .001f,
            "Chase sprites need to match the vehicle width and ground the nearest tires in both camera views.");
        Check(level.PlayerShadow is { Kind: SpriteKind.GroundPlane } shadow &&
                shadow.Position == scene.PlayerPose.Position &&
                palette.Layers[shadow.TextureLayer] == "textures/highway/car/player-contact-shadow.png" &&
                scene.CaptureFrame().PlayerShadow == null,
            "The chase contact shadow must follow the physical car on the road.");
        Check(firstFrame.Hood is { Kind: SpriteKind.GroundPlane } hood &&
              palette.Layers[hood.TextureLayer] == "textures/highway/car/capital-car-hood.png" &&
              ((RenderFrame)firstFrame).DynamicSprites.Contains(hood) && level.Hood == null && elevated.Hood == null,
            "The rendered hood should use the grand tourer's hood texture and only appear in the cockpit.");

        var fourViewDef = new SpriteDefinition
        {
            Id = 9901,
            RaycastTransparent = true,
            Collides = true,
            PassageId = 3000,
            TextureLayer = 0,
            Texture = "textures/highway/car/capital-car-atlas.png",
            Atlas = new()
            {
                Directions = 4,
                Frames = Enumerable.Range(0, 4).Select(i => new AtlasFrame { X = i * 100, Y = 0, Width = 100 + i * 20, Height = 80 }).ToArray()
            }
        };
        var twelveViewDef = new SpriteDefinition
        {
            Id = 9902,
            RaycastTransparent = true,
            Collides = true,
            PassageId = 3000,
            TextureLayer = 4,
            Texture = "textures/highway/car/peasant-car-atlas.png",
            Atlas = new()
            {
                Directions = 12,
                Frames = Enumerable.Range(0, 12).Select(i => new AtlasFrame { X = i * 64, Y = 0, Width = 64 + (i % 3) * 16, Height = 64 }).ToArray()
            }
        };
        var fourViewCar = new CarAppearance(fourViewDef, gameplay.Car);
        var twelveViewCar = new CarAppearance(twelveViewDef, gameplay.Car);
        var mixedCatalog = twelveViewCar.AddTextures(fourViewCar.AddTextures(new TextureCatalog(new Dictionary<uint, string?>(), new Dictionary<uint, AtlasFrame>())));
        var playerHeading = scene.Player.Transform.Rotation;
        var sideObserver = scene.PlayerPose.Position + new Vector2(-playerHeading.Y, playerHeading.X);
        var fourSprite = fourViewCar.CreateSprite(scene.Player, sideObserver);
        var twelveSprite = twelveViewCar.CreateSprite(scene.Player, sideObserver);
        Check(mixedCatalog.Layers.Count == 16 &&
                fourSprite.Atlas?.Directions == 4 && twelveSprite.Atlas?.Directions == 12 &&
                fourSprite.ViewFrame(sideObserver) == 1 && twelveSprite.ViewFrame(sideObserver) == 3,
            $"Different car objects could not simultaneously use distinct directional view counts (layers={mixedCatalog.Layers.Count}, f4={fourSprite.ViewFrame(sideObserver)}, f12={twelveSprite.ViewFrame(sideObserver)}).");

        scene.SetPaused(true);
        scene.Update(250);
        Check(initial.SequenceEqual(Capture(scene)), "Traffic advanced or changed decisions while paused.");
        scene.SetPaused(false);

        var previous = initial.ToDictionary(pose => pose.Id);
        var current = new Dictionary<int, TrafficPose>(trafficCapacity);
        var moved = false;
        var slowedWhileBraking = false;
        var changingLanes = false;
        var completedLaneChange = false;
        var passedObstacle = false;
        var playerSpeedLimit = ((CarObject)scene.Player).Settings.Asphalt.MaxForwardSpeed;
        for (var frame = 0; frame < 1500; frame++)
        {
            scene.Update(FrameTime);
            var traffic = Capture(scene);
            if (traffic.Length > trafficCapacity)
                throw new Exception("The traffic population exceeded its bound.");
            foreach (var vehicle in scene.Traffic!.Vehicles)
            {
                var car = vehicle.Car;
                var pose = car.Transform;
                var collider = new OrientedBoxCollider(highway.NavigationMap, car.Settings.Length, car.Settings.Width);
                if (!collider.CanOccupy(pose.Position, pose.Rotation) || car.Controller.Speed >= playerSpeedLimit)
                    throw new Exception($"Traffic car {vehicle.Id} exceeded the player speed limit or entered blocked road at {pose.Position}.");
                var localSection = (int)pose.Position.Y / GeneratedHighway.SectionLength;
                var row = pose.Position.Y % GeneratedHighway.SectionLength;
                passedObstacle |= vehicle.Driver.DirectionSign > 0 && highway.ObstacleAt(highway.FirstSection + localSection) is { } obstacle &&
                    row >= obstacle.Row && row < obstacle.Row + 2;
            }
            foreach (var pose in traffic)
            {
                if (!current.TryAdd(pose.Id, pose))
                    throw new Exception($"The traffic population reused live ID {pose.Id}.");
                if (!previous.TryGetValue(pose.Id, out var before)) continue;
                moved |= pose.Position.Y - before.Position.Y > .02f;
                slowedWhileBraking |= pose.Braking && before.Speed - pose.Speed > .01f;
                changingLanes |= pose.TargetLane != pose.Lane;
                completedLaneChange |= pose.Lane != before.Lane;
            }
            (previous, current) = (current, previous);
            current.Clear();
        }
        Check(moved && slowedWhileBraking, "Traffic did not drive forward and occasionally slow under braking.");
        Check(changingLanes && completedLaneChange, "Traffic did not attempt and complete a lane change.");
        Check(passedObstacle, "The test traffic never passed a generated road obstruction.");

        using var rebased = await LoadScene(seed);
        var rebasedHighway = (GeneratedHighway)rebased.Map;
        var beforeRebase = Capture(rebased).ToDictionary(pose => pose.Id);
        rebased.Character.AddTextures(rebasedHighway.RendererMap.Textures);
        var originalLayers = rebased.Traffic!.Vehicles.Zip(rebased.CaptureFrame().Traffic)
            .ToDictionary(pair => pair.First.Id, pair => pair.Second.TextureLayer);
        var player = (CarObject)rebased.Player;
        var y = rebasedHighway.Spawn.Y + GeneratedHighway.SectionLength;
        var firstSection = rebasedHighway.FirstSection;
        player.Controller.ResolveCarContact(new(rebasedHighway.RoadAt(y).Center, y), Vector2.Zero);
        rebased.Update(0);
        var retained = Capture(rebased).Where(pose => beforeRebase.ContainsKey(pose.Id)).ToArray();
        Check(rebasedHighway.FirstSection == firstSection + 1 && retained.Length > 0 &&
                retained.All(pose => RemainedInWorldSpace(beforeRebase[pose.Id], pose)),
            "Moving the highway window changed the world position, speed, or intent of a retained vehicle.");
        Check(rebased.Traffic.Vehicles.Zip(rebased.CaptureFrame().Traffic).All(pair =>
                !originalLayers.TryGetValue(pair.First.Id, out var layer) || layer == pair.Second.TextureLayer),
            "Moving the highway window changed a retained vehicle's body style.");
        var mergedFromClosingLane = false;
        for (var window = 0; window < 12; window++)
        {
            player.Controller.ResolveCarContact(new(rebasedHighway.RoadAt(y).Center, y), Vector2.Zero);
            for (var frame = 0; frame < 45; frame++)
            {
                rebased.Update(FrameTime);
                foreach (var vehicle in rebased.Traffic!.Vehicles)
                {
                    var trafficDriver = vehicle.Driver;
                    var roadAhead = rebasedHighway.RoadAt(vehicle.Car.Transform.Position.Y + 29);
                    mergedFromClosingLane |= trafficDriver.TargetLane < trafficDriver.Lane &&
                        roadAhead.WidthOfLane(trafficDriver.Lane) < GeneratedHighway.MinimumMergeLaneWidth &&
                        roadAhead.WidthOfLane(trafficDriver.TargetLane) >= GeneratedHighway.MinimumMergeLaneWidth;
                }
            }
        }
        Check(rebasedHighway.FirstSection == firstSection + 13 &&
                rebased.Traffic!.Vehicles.Count > 0 && rebased.Traffic.Vehicles.Count <= trafficCapacity &&
                rebased.Traffic.Vehicles.All(car => !beforeRebase.ContainsKey(car.Id)),
            "Traffic did not retire and refill its bounded population as the player advanced.");

        Check(mergedFromClosingLane, "Traffic did not steer into a continuing lane before its current lane closed.");

        using var restarted = await LoadScene(seed);
        var first = restarted.Traffic!.Vehicles.Where(vehicle => vehicle.Driver.DirectionSign > 0).MinBy(vehicle => vehicle.Car.Transform.Position.Y)!.Car;
        var driver = (CarObject)restarted.Player;
        var firstPose = first.Transform;
        var gap = (driver.Settings.Length + first.Settings.Length) / 2 + .08f;
        driver.Transform = driver.Transform with { Rotation = firstPose.Rotation };
        driver.Controller.ResolveCarContact(firstPose.Position - firstPose.Rotation * gap, firstPose.Rotation * 16);
        var contact = false;
        for (var frame = 0; frame < 8 && !contact; frame++)
        {
            restarted.Update(FrameTime);
            var audio = restarted.CaptureAudioFrame(restarted.CaptureFrame(), true, FrameTime / 1000);
            contact = audio.Impacts.Any(impact => impact.Material == "car");
        }
        Check(contact && driver.Controller.Speed < 15, "The player could drive through a traffic vehicle instead of contacting it.");

        using var headOn = await LoadScene(seed);
        var oncoming = headOn.Traffic!.Vehicles.Where(vehicle => vehicle.Driver.DirectionSign < 0)
            .MinBy(vehicle => vehicle.Car.Transform.Position.Y)!.Car;
        var headOnPlayer = (CarObject)headOn.Player;
        var oncomingPose = oncoming.Transform;
        var headOnGap = (headOnPlayer.Settings.Length + oncoming.Settings.Length) / 2 + .1f;
        headOnPlayer.Transform = headOnPlayer.Transform with { Rotation = -oncomingPose.Rotation };
        headOnPlayer.Controller.ResolveCarContact(oncomingPose.Position + oncomingPose.Rotation * headOnGap,
            -oncomingPose.Rotation * 12);
        headOn.Update(FrameTime);
        var headOnAudio = headOn.CaptureAudioFrame(headOn.CaptureFrame(), true, FrameTime / 1000);
        Check(headOnAudio.Impacts.Any(impact => impact.Material == "car") && headOnPlayer.Controller.Speed < 12,
            "Driving against traffic did not produce a head-on collision.");

        var approachingDriver = PlaceEncounter(sparse, hornScenario: false);
        var playerContact = false;
        var originalLane = approachingDriver.Driver.Lane;
        sparse.Update(FrameTime);
        Check(approachingDriver.Driver.TargetLane == originalLane,
            "A civilian should hold its lane when an oncoming player is still beyond its reaction window.");
        var evaded = false;
        for (var i = 0; i < 270; i++)
        {
            sparse.Update(FrameTime);
            evaded |= approachingDriver.Driver.TargetLane != originalLane && MathF.Abs(approachingDriver.Driver.Steering) > .5f;
            playerContact |= sparse.CaptureAudioFrame(sparse.CaptureFrame(), true, FrameTime / 1000).Impacts
                .Any(impact => impact.SourceId == 1000 + approachingDriver.Id);
        }
        Check(evaded && !playerContact && sparse.PlayerPose.Position.Y < approachingDriver.Car.Transform.Position.Y,
            "A civilian with a clear neighboring lane should evade a head-on encounter before passing the player.");

        var fastRun = await new GameSceneLoader(assets, graphics, slowerTraffic).LoadHighwayAsync(seed);
        using var fastEncounter = new GameScene(fastRun.Map, fastRun.Character, new FakeKeyboard(), new FakeMouse(), graphics, slowerTraffic);
        var fastOncoming = PlaceEncounter(fastEncounter, hornScenario: false, headOnSpeed: 20, headOnPlayerRow: 38);
        var fastImpact = false;
        for (var i = 0; i < 100; i++)
        {
            fastEncounter.Update(FrameTime);
            fastImpact |= fastEncounter.CaptureAudioFrame(fastEncounter.CaptureFrame(), true, FrameTime / 1000).Impacts
                .Any(impact => impact.SourceId == 1000 + fastOncoming.Id);
        }
        Check(!fastImpact && fastEncounter.PlayerPose.Position.Y < fastOncoming.Car.Transform.Position.Y,
            "A civilian should clear an open lane in time for a head-on pass at 216 km/h without a horn warning.");

        using var blocked = await LoadScene(seed);
        var blockedVehicle = PlaceEncounter(blocked, hornScenario: false);
        var blockedLane = blockedVehicle.Driver.Lane;
        var occupied = Enumerable.Repeat(new HighwayTrafficLane(false, false, float.PositiveInfinity), GeneratedHighway.MaxLanes).ToArray();
        occupied[blockedLane - GeneratedHighway.FirstLane] = new(true, false, float.PositiveInfinity, PlayerWarning.HeadOn, EscapeSide: -1);
        blockedVehicle.Driver.Update(blocked.Map, blockedVehicle.Car, occupied, FrameTime / 1000);
        Check(blockedVehicle.Driver.Braking && blockedVehicle.Driver.Steering > .1f && blockedVehicle.Driver.TargetLane == blockedLane,
            "A civilian should brake early and steer away within its lane when a head-on escape lane is blocked.");
        occupied[blockedLane - GeneratedHighway.FirstLane] = new(true, false, float.PositiveInfinity, PlayerWarning.Imminent, EscapeSide: -1);
        blockedVehicle.Driver.Update(blocked.Map, blockedVehicle.Car, occupied, FrameTime / 1000);
        Check(blockedVehicle.Driver.Braking && blockedVehicle.Driver.TargetLane == blockedLane,
            "A blocked driver should brake for a car entering from the side.");

        var sightCells = new RenderCell[12];
        sightCells[5] = new(0, 0, 0, RenderCellFlags.StopsRay | RenderCellFlags.Wall);
        var sightMap = new RenderMap(4, 3, sightCells, [], [], new TextureCatalog([]), 0);
        Check(!TrafficSight.IsClear(sightMap, new(.5f, 1.5f), new(3.5f, 1.5f)) &&
              TrafficSight.IsClear(sightMap, new(.5f, .5f), new(3.5f, .5f)),
            "Traffic sight should stop at the wall and remain clear down an open lane.");

        var mergeRun = await new GameSceneLoader(assets, graphics, slowerTraffic).LoadHighwayAsync(seed);
        using var merge = new GameScene(mergeRun.Map, mergeRun.Character, new FakeKeyboard(), new FakeMouse(), graphics, slowerTraffic);
        var meeting = PlaceEncounter(merge, hornScenario: false);
        var meetingLane = meeting.Driver.Lane;
        var entrySide = meetingLane > GeneratedHighway.FirstLane ? 1 : -1;
        var entryY = meeting.Car.Transform.Position.Y + 9;
        var entryVelocity = new Vector2(-entrySide * .95f, -4);
        merge.Player.Transform = merge.Player.Transform with { Rotation = Vector2.Normalize(entryVelocity) };
        merge.Player.Controller.ResolveCarContact(new(merge.Map.RoadAt(entryY).LaneCenter(meetingLane) + entrySide * 1.04f, entryY),
            entryVelocity);
        merge.Update(FrameTime);
        Check(meeting.Driver.TargetLane == meetingLane - entrySide,
            "A civilian meeting a car entering from the side should select the clear lane away from the approaching car.");

        occupied[blockedLane - GeneratedHighway.FirstLane] = new(true, false, float.PositiveInfinity, PlayerWarning.Horn, EscapeSide: -1);
        blockedVehicle.Driver.Update(blocked.Map, blockedVehicle.Car, occupied, FrameTime / 1000);
        Check(blockedVehicle.Driver.Braking && blockedVehicle.Driver.Steering > 0 && blockedVehicle.Driver.TargetLane == blockedLane,
            "A honked-at driver with no gap should slow and move aside within its lane.");
        CheckPanicSwerves(blocked.Map, gameplay.Traffic.CreateCarSettings(gameplay.Car),
            gameplay.Traffic.WallWreckImpactKph, Check);

        var hornKey = new KeyboardState();
        var hornRun = await new GameSceneLoader(assets, graphics, slowerTraffic).LoadHighwayAsync(seed);
        using var yielding = new GameScene(hornRun.Map, hornRun.Character, hornKey, new FakeMouse(), graphics, slowerTraffic);
        var honkedAt = PlaceEncounter(yielding, hornScenario: true);
        var travelLane = honkedAt.Driver.Lane;
        yielding.Player.Controller.ResolveCarContact(yielding.PlayerPose.Position, Vector2.UnitY);
        yielding.Update(FrameTime);
        Check(honkedAt.Driver.TargetLane == travelLane, "A civilian unexpectedly yielded before hearing the horn.");
        hornKey.Press("KeyF");
        yielding.Update(FrameTime);
        var hornFrame = yielding.CaptureFrame();
        Check(honkedAt.Driver.TargetLane != travelLane &&
              yielding.CaptureAudioFrame(hornFrame, true, FrameTime / 1000).HornPosition == yielding.PlayerPose.Position &&
              hornFrame.DynamicLights.Count(light => light is { Kind: LightKind.Spot, CastShadows: true, Range: > 28 }) == 2,
            "F should make a civilian yield and trigger a horn sound and two high beams in daylight.");
        yielding.Update(FrameTime);
        Check(yielding.CaptureAudioFrame(yielding.CaptureFrame(), true, FrameTime / 1000).HornPosition == null,
            "Holding F should play a single horn sound.");
        for (var i = 0; i < 20; i++) yielding.Update(FrameTime);
        Check(yielding.CaptureFrame().DynamicLights.All(light => !light.CastShadows),
            "The horn should flash the high beams briefly.");

        var passRun = await new GameSceneLoader(assets, graphics, slowerTraffic).LoadHighwayAsync(seed);
        using var passing = new GameScene(passRun.Map, passRun.Character, new FakeKeyboard(), new FakeMouse(), graphics, slowerTraffic);
        var passed = PlaceEncounter(passing, hornScenario: true);
        var passedLane = passed.Driver.Lane;
        var passedY = passed.Car.Transform.Position.Y + 3;
        var passedRoad = passing.Map.RoadAt(passedY);
        var side = passedLane == GeneratedHighway.FirstLane ? 1 : -1;
        var mergeBack = new Vector2(-side * 2, 13);
        passing.Player.Transform = passing.Player.Transform with { Rotation = Vector2.Normalize(mergeBack) };
        passing.Player.Controller.ResolveCarContact(new(passedRoad.LaneCenter(passedLane + side), passedY), mergeBack);
        for (var i = 0; i < 30; i++) passing.Update(FrameTime);
        Check(passed.Driver.TargetLane == passedLane && !passed.Driver.Braking,
            "A civilian should hold its lane and speed while a faster player finishes passing and pulls away.");

        var noHornAssist = slowerTraffic with { Traffic = slowerTraffic.Traffic with { HornInfluence = 0 } };
        var noAssistRun = await new GameSceneLoader(assets, graphics, noHornAssist).LoadHighwayAsync(seed);
        var noAssistKey = new KeyboardState();
        using var noAssist = new GameScene(noAssistRun.Map, noAssistRun.Character, noAssistKey, new FakeMouse(), graphics, noHornAssist);
        var unyielding = PlaceEncounter(noAssist, hornScenario: true);
        noAssistKey.Press("KeyF");
        noAssist.Update(FrameTime);
        var noAssistFrame = noAssist.CaptureFrame();
        Check(unyielding.Driver.TargetLane == unyielding.Driver.Lane &&
              noAssist.CaptureAudioFrame(noAssistFrame, true, FrameTime / 1000).HornPosition.HasValue &&
              noAssistFrame.DynamicLights.Count(light => light is { Kind: LightKind.Spot, CastShadows: true, Range: > 28 }) == 2,
            "Zero horn influence should suppress civilian yielding while retaining the horn and high beams.");
        return count;
    }

    private static void CheckPanicSwerves(GeneratedHighway map, CarSettings settings, float wallWreckImpactKph,
        Action<bool, string> check)
    {
        const float speed = 7;
        var y = -map.FirstSection * GeneratedHighway.SectionLength + 7;
        var road = map.RoadAt(y);
        var outsideLane = GeneratedHighway.FirstLane + road.LaneCount - 1;
        var wallDriver = new HighwayTrafficDriver(outsideLane, speed, new Random(1), 1, usesRamp: false);
        using var wallCar = CreateCar(wallDriver, outsideLane);
        var wreckSpeed = wallWreckImpactKph / GameplaySettings.KilometersPerHourPerBlockPerSecond;
        var wallVehicle = new HighwayTraffic.Vehicle(1, wallCar, wallDriver, CivilianModel.Wagon, wreckSpeed);
        var observations = new HighwayTrafficLane[GeneratedHighway.MaxLanes];
        var wallImpact = false;
        var crossedEdge = false;
        wallCar.Controller.WorldImpact += _ => wallImpact = true;
        TriggerPanic(wallDriver, wallCar, outsideLane);
        for (var i = 0; i < 87 && !wallVehicle.Wrecked; i++)
        {
            wallDriver.Update(map, wallCar, observations, FrameTime / 1000);
            wallVehicle.Update(FrameTime);
            var position = wallCar.Transform.Position;
            crossedEdge |= position.X > map.RoadAt(position.Y).RightEdge;
        }
        check(crossedEdge && wallImpact,
            "A trapped driver should swerve across the shoulder and be able to strike the roadside wall.");
        check(wallVehicle.Wrecked && wallCar.Controller.Speed == 0,
            "A hard panic collision with a roadside wall should leave a stationary wreck.");

        var innerLane = outsideLane - 1;
        var panicDriver = new HighwayTrafficDriver(innerLane, speed, new Random(2), 1, usesRamp: false);
        using var panicCar = CreateCar(panicDriver, innerLane);
        using var otherCar = CreateCar(new FakeKeyboard(), outsideLane);
        TriggerPanic(panicDriver, panicCar, innerLane);
        check(panicDriver.TargetLane == outsideLane && !panicDriver.Braking,
            "An imminent head-on threat should send a trapped driver toward an occupied lane.");
        var carImpact = false;
        for (var i = 0; i < 65 && !carImpact; i++)
        {
            panicDriver.Update(map, panicCar, observations, FrameTime / 1000);
            panicCar.Update(FrameTime);
            otherCar.Update(FrameTime);
            carImpact = CarContact.Resolve(panicCar, otherCar, map.NavigationMap, FrameTime / 1000,
                firstStopped: false, secondStopped: false) is { Speed: > 0 };
        }
        check(carImpact, "A committed panic swerve should be able to collide with another vehicle.");
        check(FindReachableRampEscape(), "A trapped driver next to a connected ramp should be able to escape onto it.");

        CarObject CreateCar(IKeyboardInput input, int lane)
        {
            var car = new CarObject(input, new FakeMouse(), map.NavigationMap, settings);
            car.Transform = car.Transform with { Rotation = Vector2.UnitY };
            car.Controller.ResolveCarContact(new(road.LaneCenter(lane), y), Vector2.UnitY * speed);
            return car;
        }

        void TriggerPanic(HighwayTrafficDriver driver, CarObject car, int lane, int side = 1)
        {
            var index = lane - GeneratedHighway.FirstLane;
            observations[index] = new(true, false, 0, PlayerWarning.ImminentHeadOn, EscapeSide: side);
            driver.Update(map, car, observations, FrameTime / 1000);
            observations[index] = default;
        }

        bool FindReachableRampEscape()
        {
            for (var window = 0; window < 14; window++)
            {
                for (var row = 3 * GeneratedHighway.SectionLength; row < 4 * GeneratedHighway.SectionLength; row++)
                {
                    if (map.RampAt(row) is not { } ramp) continue;
                    var main = map.RoadAt(row);
                    var rampOffset = MathF.Abs(ramp.Center - main.Center) - main.HalfWidth;
                    if (rampOffset <= 0 || rampOffset > ramp.HalfWidth + .4f) continue;
                    var side = Math.Sign(ramp.Center - main.Center);
                    var lane = GeneratedHighway.FirstLane + (side < 0 ? 0 : main.LaneCount - 1);
                    var driver = new HighwayTrafficDriver(lane, speed, new Random(3), 1, usesRamp: false);
                    using var car = CreateCar(driver, lane);
                    var heading = Vector2.Normalize(new Vector2(map.RoadAt(row + .5f).LaneCenter(lane) -
                        map.RoadAt(row - .5f).LaneCenter(lane), 1));
                    car.Transform = car.Transform with { Rotation = heading };
                    car.Controller.ResolveCarContact(new(main.LaneCenter(lane), row), heading * speed);
                    TriggerPanic(driver, car, lane, side);
                    for (var i = 0; i < 88; i++)
                    {
                        driver.Update(map, car, observations, FrameTime / 1000);
                        car.Update(FrameTime);
                    }
                    if (driver.UsesRamp) return true;
                }
                var nextWindow = new Vector2(map.RoadAt(194).Center, 194);
                map.TryAdvance(ref nextWindow);
            }
            return false;
        }
    }

    private static HighwayTraffic.Vehicle PlaceEncounter(GameScene scene, bool hornScenario,
        float headOnSpeed = 6.3f, float headOnPlayerRow = 47)
    {
        var civilian = scene.Traffic!.Vehicles.First(vehicle => vehicle.Driver.DirectionSign > 0);
        var sectionStart = -scene.Map.FirstSection * GeneratedHighway.SectionLength;
        var lane = civilian.Driver.Lane;
        var civilianY = sectionStart + (hornScenario ? 26 : 7);
        var playerY = sectionStart + (hornScenario ? 14 : headOnPlayerRow);
        var playerHeading = hornScenario ? Vector2.UnitY : -Vector2.UnitY;
        civilian.Car.Transform = civilian.Car.Transform with { Rotation = Vector2.UnitY };
        civilian.Car.Controller.ResolveCarContact(new(scene.Map.RoadAt(civilianY).LaneCenter(lane), civilianY),
            Vector2.UnitY * civilian.Driver.CruiseSpeed);
        scene.Player.Transform = scene.Player.Transform with { Rotation = playerHeading };
        scene.Player.Controller.ResolveCarContact(new(scene.Map.RoadAt(playerY).LaneCenter(lane), playerY),
            playerHeading * (hornScenario ? civilian.Driver.CruiseSpeed : headOnSpeed));
        return civilian;
    }

    private static bool RemainedInWorldSpace(TrafficPose before, TrafficPose after) =>
        before.Id == after.Id && Vector2.DistanceSquared(before.Position,
            after.Position + Vector2.UnitY * GeneratedHighway.SectionLength) < .000001f &&
        before.Direction == after.Direction && before.Speed == after.Speed && before.CruiseSpeed == after.CruiseSpeed &&
        before.Lane == after.Lane && before.TargetLane == after.TargetLane && before.Braking == after.Braking;

    private static TrafficPose[] Capture(GameScene scene) => scene.Traffic!.Vehicles
        .Select(vehicle => new TrafficPose(vehicle.Id, vehicle.Car.Transform.Position, vehicle.Car.Transform.Rotation,
            vehicle.Car.Controller.Speed, vehicle.Driver.CruiseSpeed, vehicle.Driver.Lane, vehicle.Driver.TargetLane,
            vehicle.Driver.Braking))
        .ToArray();
}
