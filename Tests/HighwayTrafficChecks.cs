using System.Numerics;
using RaceImperialis.Game;
using RaceImperialis.Game.Player;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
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

        async Task<GameScene> LoadScene(int highwaySeed)
        {
            var loaded = await loader.LoadHighwayAsync(highwaySeed);
            return new GameScene(loaded.Map, loaded.Character, new FakeKeyboard(), new FakeMouse(), graphics, gameplay);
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
        RenderFrame firstFrame = scene.CaptureFrame();
        string[] trafficTextures =
        [
            "textures/highway/car/peasant-car-atlas.png",
            "textures/highway/car/peasant-sedan-atlas.png",
            "textures/highway/car/peasant-hatchback-atlas.png"
        ];
        Check(firstFrame.DynamicSprites.Count == initial.Length &&
                firstFrame.DynamicSprites.Select(sprite => palette.Layers[sprite.TextureLayer]).ToHashSet()
                    .SetEquals(trafficTextures) &&
                trafficTextures.All(texture => File.Exists(Path.Combine(root, "RaceImperialis", "Content", texture))) &&
                firstFrame.DynamicSprites.All(sprite => sprite.Atlas is { Directions: 16, Frames.Length: 16 } atlas &&
                    Enumerable.Range(0, atlas.Directions).All(view => palette.Layers.TryGetValue(sprite.TextureLayer + (uint)view, out var path) &&
                        path == palette.Layers[sprite.TextureLayer]) &&
                    Enumerable.Range(0, atlas.Directions).All(view =>
                    {
                        var frame = atlas.Frames[view];
                        var expectedAspect = (float)frame.Width / frame.Height;
                        var renderedAspect = sprite.ViewWidth(view) / sprite.Scale.Y;
                        return MathF.Abs(renderedAspect - expectedAspect) < 0.001f;
                    })),
            "The traffic vehicles need three body styles with 16 undistorted texture views each.");
        replay.Character.AddTextures(replay.Map.RendererMap.Textures);
        Check(firstFrame.DynamicSprites.Select(sprite => sprite.TextureLayer).SequenceEqual(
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
        return count;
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
