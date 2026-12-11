using System.Numerics;
using RaceImperialis.Game;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Physics;

internal static class HighwayTrafficChecks
{
    private const float FrameTime = 1000f / 60;
    private const float KilometresPerHourPerTile = CarSettings.MetersPerBlock * 3.6f;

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
        var playerCar = (CarObject)scene.Player;
        var civilian = scene.Traffic!.Vehicles.First(vehicle => vehicle.Driver.DirectionSign > 0).Car;
        var approaching = scene.Traffic.Vehicles.Where(vehicle => vehicle.Driver.DirectionSign < 0).ToArray();
        Check(approaching.Length >= 2 && approaching.All(vehicle => vehicle.Car.Transform.Rotation.Y < 0 &&
                vehicle.Car.Controller.Velocity.Y < 0 &&
                vehicle.Car.Transform.Position.X < highway.RoadAt(vehicle.Car.Transform.Position.Y).Center),
            "Oncoming traffic did not spawn facing and moving toward the player on the opposing carriageway.");
        var playerWidth = playerCar.Settings.Width * CarSettings.MetersPerBlock;
        var civilianWidth = civilian.Settings.Width * CarSettings.MetersPerBlock;
        var laneWidth = highway.RendererMap.RoadLaneWidth * CarSettings.MetersPerBlock;
        Check(MathF.Abs(laneWidth - 3.6f) < .01f &&
                civilianWidth is >= 1.75f and <= 1.85f && playerWidth / civilianWidth is > 1 and < 1.10f &&
                playerCar.Settings.Length / civilian.Settings.Length is > 1 and < 1.10f,
            "The highway lanes or vehicle footprints are out of scale.");
        Check(initial.Length >= 2 && initial.Length <= HighwayTraffic.MaxVehicles &&
                initial.All(pose => pose.Position.Y > scene.PlayerPose.Position.Y),
            "The highway did not start with a bounded group of vehicles ahead of the player.");
        Check(initial.SequenceEqual(Capture(replay)) && !initial.SequenceEqual(Capture(differentSeed)),
            "Traffic spawn positions or driving profiles did not follow the highway seed.");
        var palette = scene.Character.AddTextures(highway.RendererMap.Textures);
        RenderFrame firstFrame = scene.CaptureFrame();
        const string trafficTexture = "textures/highway/car/peasant-car-atlas.png";
        var trafficAsset = Path.Combine(root, "RaceImperialis", "Content", trafficTexture);
        Check(firstFrame.DynamicSprites.Count == initial.Length && File.Exists(trafficAsset) &&
                firstFrame.DynamicSprites.All(sprite => sprite.Atlas is { Directions: 8 } &&
                    Enumerable.Range(0, 8).All(view => palette.Layers.TryGetValue(sprite.TextureLayer + (uint)view, out var path) &&
                        path == trafficTexture)),
            "The traffic vehicles did not reach the cockpit render frame with every civilian texture view.");
        var cruiseSpeeds = initial.Select(pose => pose.CruiseSpeed * KilometresPerHourPerTile).ToArray();
        Check(cruiseSpeeds.Average() is >= 70 and <= 90 && cruiseSpeeds.Max() - cruiseSpeeds.Min() >= 5 &&
                cruiseSpeeds.All(speed => speed is >= 55 and <= 105),
            "Traffic cruise speeds did not vary around 80 km/h.");

        scene.SetPaused(true);
        scene.Update(250);
        Check(initial.SequenceEqual(Capture(scene)), "Traffic advanced or changed decisions while paused.");
        scene.SetPaused(false);

        var previous = initial.ToDictionary(pose => pose.Id);
        var moved = false;
        var slowedWhileBraking = false;
        var changingLanes = false;
        var completedLaneChange = false;
        var passedObstacle = false;
        var playerSpeedLimit = ((CarObject)scene.Player).Settings.Asphalt.MaxForwardSpeed;
        for (var frame = 0; frame < 1500; frame++)
        {
            scene.Update(FrameTime);
            replay.Update(FrameTime);
            var traffic = Capture(scene);
            if (!traffic.SequenceEqual(Capture(replay)))
                throw new Exception($"A same-seed traffic replay diverged at frame {frame}.");
            if (traffic.Length > HighwayTraffic.MaxVehicles || traffic.Select(pose => pose.Id).Distinct().Count() != traffic.Length)
                throw new Exception("The traffic population exceeded its bound or reused a live ID.");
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
                if (!previous.TryGetValue(pose.Id, out var before)) continue;
                moved |= pose.Position.Y - before.Position.Y > .02f;
                slowedWhileBraking |= pose.Braking && before.Speed - pose.Speed > .01f;
                changingLanes |= pose.TargetLane != pose.Lane;
                completedLaneChange |= pose.Lane != before.Lane;
            }
            previous = traffic.ToDictionary(pose => pose.Id);
        }
        Check(moved && slowedWhileBraking, "Traffic did not drive forward and occasionally slow under braking.");
        Check(changingLanes && completedLaneChange, "Traffic did not attempt and complete a lane change.");
        Check(passedObstacle, "The test traffic never passed a generated road obstruction.");

        using var rebased = await LoadScene(seed);
        var rebasedHighway = (GeneratedHighway)rebased.Map;
        var beforeRebase = Capture(rebased).ToDictionary(pose => pose.Id);
        var player = (CarObject)rebased.Player;
        var y = rebasedHighway.Spawn.Y + GeneratedHighway.SectionLength;
        var firstSection = rebasedHighway.FirstSection;
        player.Controller.ResolveCarContact(new(rebasedHighway.RoadAt(y).Center, y), Vector2.Zero);
        rebased.Update(0);
        var retained = Capture(rebased).Where(pose => beforeRebase.ContainsKey(pose.Id)).ToArray();
        Check(rebasedHighway.FirstSection == firstSection + 1 && retained.Length > 0 &&
                retained.All(pose => RemainedInWorldSpace(beforeRebase[pose.Id], pose)),
            "Moving the highway window changed the world position, speed, or intent of a retained vehicle.");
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
                rebased.Traffic!.Vehicles.Count is > 0 and <= HighwayTraffic.MaxVehicles &&
                rebased.Traffic.Vehicles.All(car => !beforeRebase.ContainsKey(car.Id)),
            "Traffic did not retire and refill its bounded population as the player advanced.");

        Check(mergedFromClosingLane, "Traffic did not steer into a continuing lane before its current lane closed.");

        using var restarted = await LoadScene(seed);
        Check(initial.SequenceEqual(Capture(restarted)), "Reloading a seed did not reset traffic.");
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
