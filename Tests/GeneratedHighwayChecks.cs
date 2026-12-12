using System.Globalization;
using System.Numerics;
using RaceImperialis.Audio;
using RaceImperialis.Game;
using RaceImperialis.Game.Player;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Physics;

internal static class GeneratedHighwayChecks
{
    public static async Task<int> RunAsync(string root)
    {
        var count = 0;
        void Check(bool value, string message)
        {
            count++;
            if (!value) throw new Exception(message);
        }

        var contentRoot = Path.Combine(root, "RaceImperialis", "Content");
        var source = new DirectoryAssetSource(contentRoot);
        var graphics = (await source.ReadJsonAsync<RendererSettings>("graphics-settings.json"))!;
        var gameplay = (await source.ReadJsonAsync<GameplaySettings>("gameplay-settings.json"))!;
        graphics.Validate();
        gameplay.Validate();
        var sound = await source.ReadJsonAsync<SoundSettings>("audio-settings.json");
        sound.Validate();
        graphics.RenderDistance = GeneratedHighway.MaxRenderDistance;
        var cameraMargin = graphics.RenderDistance + gameplay.Car.CameraFollowDistance;
        var loader = new GameSceneLoader(source, graphics, gameplay);
        const int seed = 1942;
        var loaded = await loader.LoadHighwayAsync(seed);
        var variation = await loader.LoadHighwayAsync(seed + 1);
        var map = loaded.Map;
        var initialLayout = map.WorldMap;
        var lantern = await source.ReadJsonAsync<SpriteGroupDefinition>("objects/highway/group-lantern.json");
        var obelisk = await source.ReadJsonAsync<SpriteGroupDefinition>("objects/highway/group-obelisk.json");
        var pillarIds = new HashSet<int> { lantern.Id, obelisk.Id };
        var textures = map.RendererMap.Textures;
        var initialSection = map.FirstSection;
        var initialRevision = map.Revision;
        Check(!SameLayout(initialLayout, variation.Map.WorldMap),
            "Changing the seed did not vary the starting highway window.");
        CheckCockpit(variation.Map, variation.Character, graphics, gameplay, Check);
        Check(map.RendererMap.Sky is { } sky && File.Exists(Path.Combine(contentRoot, sky.Texture)),
            "The generated highway sky texture is missing.");
        var gantry = await source.ReadJsonAsync<SpriteDefinition>("objects/highway/sprite-gantry-sign.json");
        var openingSigns = map.RendererMap.Sprites.Where(sprite => sprite.TextureLayer == gantry.TextureLayer &&
            sprite.Position.Y >= map.Spawn.Y &&
            sprite.Position.Y < (MathF.Floor(map.Spawn.Y / GeneratedHighway.SectionLength) + 1) *
                GeneratedHighway.SectionLength).ToArray();
        Check(openingSigns.Length == 2 &&
            openingSigns[0].Position.X > openingSigns[1].Position.X &&
            openingSigns.All(sign => sign.Elevation + .5f - sign.Scale.Y / 2 > 1.9f),
            "The opening gantry needs a clear overhead sign for each carriageway.");
        var assets = loaded.Character.AddTextures(textures).Layers.Values.OfType<string>()
            .Concat(map.Music!.Tracks)
            .Concat(sound.Sfx.Clips.Values.SelectMany(paths => paths))
            .Concat(["textures/highway/cockpit/cockpit.png", "textures/highway/cockpit/steering-wheel.png",
                "textures/highway/cockpit/pendant.png"]);
        foreach (var asset in assets.Distinct())
            Check(File.Exists(Path.Combine(contentRoot, asset)), $"Missing highway asset: {asset}");

        var keyboard = new HighwaySmokeDriver();
        using var scene = new GameScene(map, loaded.Character, keyboard, new FakeMouse(), graphics, gameplay,
            enableHighwayTraffic: false);
        var car = (CarObject)scene.Player;
        var navigation = map.NavigationMap;
        var collider = new OrientedBoxCollider(navigation, car.Settings.Length, car.Settings.Width);
        foreach (var id in pillarIds)
        {
            var positions = (from x in Enumerable.Range(0, initialLayout.Length)
                from y in Enumerable.Range((int)map.Spawn.Y, 24)
                where initialLayout[x][y] == id
                select new Vector2(x + .5f, y + .5f)).ToArray();
            foreach (var side in new[] { -1, 1 })
            {
                var pillar = positions.First(position => MathF.Sign(position.X - map.Spawn.X) == side);
                var carriageway = side < 0 ? map.OpposingRoadAt(pillar.Y) : map.RoadAt(pillar.Y);
                var paintedEdge = carriageway.Center + side * carriageway.HalfWidth;
                Check(side * (pillar.X - paintedEdge) > .5f,
                    "A roadside pillar encroached on a painted driving lane.");

                var approach = side * Vector2.UnitX;
                var start = pillar - 2 * approach;
                var collision = collider.MoveAndSlide(start, approach, 2 * approach, 0, 5 * approach);
                Check(collider.CanOccupy(start, approach) && collision.Impact is { } hit &&
                        hit.CellX == (int)pillar.X && hit.CellY == (int)pillar.Y,
                    "The player could drive through a roadside pillar.");
            }
        }

        BoxImpact? firstImpact = null;
        car.Controller.WorldImpact += impact => firstImpact ??= impact;
        var spawnPosition = car.Transform.Position;
        Check(map.DistanceAt(spawnPosition) == 0, "The highway did not start at zero distance.");
        var viewSettings = new RendererSettings(1024, 768, 75) { FovDegrees = 110 };
        scene.ApplyGraphicsSettings(viewSettings);
        Check(MathF.Abs(car.Camera.Plane.Length() - viewSettings.CameraPlaneScale) < .0001f &&
              MathF.Abs(scene.CaptureFrame().AspectRatio - 4f / 3f) < .0001f &&
              car.Transform.Position == spawnPosition,
            "A graphics change did not update the highway camera in place.");
        scene.ApplyGraphicsSettings(graphics);
        keyboard.Update(scene);
        scene.SetPaused(true);
        scene.Update(200);
        Check(car.Transform.Position == spawnPosition && car.Controller.Speed == 0,
            "The highway car moved while paused.");
        scene.SetPaused(false);

        var laneCounts = new HashSet<int>();
        var tunnelStyles = new HashSet<GeneratedHighway.TunnelStyle>();
        var seenObjects = new HashSet<int>();
        void RecordObjects(int[][] grid)
        {
            foreach (var column in grid)
                foreach (var cell in column)
                    seenObjects.Add(cell);
        }
        RecordObjects(initialLayout);
        var centerObstaclePassed = false;
        var previousMarkings = map.RendererMap.RoadMarkings;
        var previousOpposing = map.RendererMap.OpposingRoadMarkings;
        var previousUpper = map.RendererMap.UpperCells;
        InspectRoadMarkings(map.RendererMap);
        Check(previousUpper.Count == map.RendererMap.Width * map.RendererMap.Height &&
              previousUpper.Any(cell => cell.IsActive),
            "Generated highway did not populate active UpperCells for overhead structures.");
        Check(map.RendererMap.Lighting is { Directional: { CastShadows: true, SkyVisibleOnly: true } } env &&
              env.Ambient.Intensity > 0 && env.Ambient.EffectiveIndoorIntensity < env.Ambient.Intensity,
            "Generated highway lighting did not configure ambient, indoor ambient, and shadow-casting directional sun.");
        Check(map.RendererMap.Lights.Count == 0 && scene.CaptureFrame().DynamicLights.Count == 0 &&
              map.RendererMap.Sprites.All(sprite => sprite.Emissive == 0),
            "A daytime start should have the street lights, vehicle lights and emissive fixtures off.");
        var sectionsPerWindow = GeneratedHighway.WindowLength / GeneratedHighway.SectionLength;
        RecordLaneCounts(0);
        for (var s = 0; s < sectionsPerWindow; s++)
            if (map.TunnelStyleAt(map.FirstSection + s) is { } style) tunnelStyles.Add(style);

        const float frameTime = 1000f / 60;
        var lastDistance = 0d;
        var lastSection = initialSection;
        var previousLayout = initialLayout;
        var sharedRows = GeneratedHighway.WindowLength - GeneratedHighway.SectionLength - 2;
        var windows = 0;
        for (var frame = 0; frame < 3000; frame++)
        {
            keyboard.Update(scene);
            scene.Update(frameTime);
            var position = car.Transform.Position;
            var distance = map.DistanceAt(position);
            if (firstImpact is { } impact)
                throw new Exception($"The highway driver hit tile ({impact.CellX}, {impact.CellY}) at distance {distance:F1}.");
            if (distance < lastDistance - .001 || distance - lastDistance > gameplay.Car.Asphalt.MaxForwardSpeed / 60 + .01)
                throw new Exception("Forward progress jumped while streaming the generated highway.");
            if (position.Y < cameraMargin || position.Y > GeneratedHighway.WindowLength - cameraMargin)
                throw new Exception("The player reached the camera's draw distance from a highway window edge.");
            var section = (int)position.Y / GeneratedHighway.SectionLength;
            var row = (int)position.Y % GeneratedHighway.SectionLength;
            centerObstaclePassed |= map.ObstacleAt(map.FirstSection + section) is { Lane: 0 } obstacle &&
                row >= obstacle.Row && row <= obstacle.Row + 1;
            lastDistance = distance;

            if (map.FirstSection == lastSection) continue;
            windows++;
            lastSection = map.FirstSection;
            var renderMap = scene.CaptureFrame().Map;
            Check(renderMap.Width == GeneratedHighway.WindowWidth && renderMap.Height == GeneratedHighway.WindowLength &&
                    renderMap.Cells.Count == GeneratedHighway.WindowWidth * GeneratedHighway.WindowLength &&
                    renderMap.UpperCells.Count == GeneratedHighway.WindowWidth * GeneratedHighway.WindowLength &&
                    ReferenceEquals(map.NavigationMap, navigation),
                "Streaming replaced the navigation binding or changed the highway window capacity.");
            var layout = map.WorldMap;
            RecordObjects(layout);
            Check(previousLayout.Zip(layout).All(columns => columns.First
                    .Skip(GeneratedHighway.SectionLength + 1).Take(sharedRows)
                    .SequenceEqual(columns.Second.Skip(1).Take(sharedRows))),
                "The map changed scenery in the overlapping rows during a section swap.");
            Check(previousUpper.Skip((GeneratedHighway.SectionLength + 1) * renderMap.Width)
                    .Take(sharedRows * renderMap.Width)
                    .SequenceEqual(renderMap.UpperCells.Skip(renderMap.Width).Take(sharedRows * renderMap.Width)),
                "Overhead UpperCells changed in the overlapping rows during a section swap.");
            previousLayout = layout;
            previousUpper = renderMap.UpperCells;
            if (map.TunnelStyleAt(map.FirstSection + sectionsPerWindow - 1) is { } nextStyle)
                tunnelStyles.Add(nextStyle);
            RecordLaneCounts((sectionsPerWindow - 1) * GeneratedHighway.SectionLength);
            InspectRoadMarkings(renderMap);
            Check(previousMarkings.Skip(GeneratedHighway.SectionLength)
                    .SequenceEqual(renderMap.RoadMarkings.Take(previousMarkings.Count - GeneratedHighway.SectionLength)),
                "Lane markings moved in the overlapping rows during a section swap.");
            Check(previousOpposing.Skip(GeneratedHighway.SectionLength)
                    .SequenceEqual(renderMap.OpposingRoadMarkings.Take(previousOpposing.Count - GeneratedHighway.SectionLength)),
                "Opposing markings moved across a streaming seam.");
            previousMarkings = renderMap.RoadMarkings;
            previousOpposing = renderMap.OpposingRoadMarkings;
        }

        Check(windows >= 10 && map.Revision == initialRevision + (ulong)windows &&
                lastDistance > GeneratedHighway.WindowLength && centerObstaclePassed,
            "The highway did not stream a long drive without unexpected revisions or seam impacts.");
        Check(laneCounts.SetEquals([2, 3, 4]), "Generated highways did not vary between two, three, and four lanes.");
        Check(tunnelStyles.SetEquals([GeneratedHighway.TunnelStyle.Building, GeneratedHighway.TunnelStyle.Bridge, GeneratedHighway.TunnelStyle.Mountain]),
            "Generated highways did not showcase all three overhead archetypes (Building, Bridge, Mountain).");
        var requiredScenery = new[]
        {
            "group-banner-imperial.json", "group-arch-banner.json", "group-chevron-left.json", "group-chevron-right.json",
            "group-statue-emperor.json", "group-statue-saint.json", "group-roadside-shrine.json",
            "group-smokestack.json", "group-airship.json", "group-brazier.json",
            "group-toll-kiosk.json", "group-timing-pylon.json"
        };
        foreach (var file in requiredScenery)
        {
            var group = await source.ReadJsonAsync<SpriteGroupDefinition>("objects/highway/" + file);
            Check(seenObjects.Contains(group.Id), $"Generated highway never placed {file} (id {group.Id}).");
        }
        var tunnelDecor = await source.ReadJsonAsync<SpriteGroupDefinition>("objects/highway/group-tunnel-decor-right.json");
        var underpassDecor = await source.ReadJsonAsync<SpriteGroupDefinition>("objects/highway/group-underpass-decor-right.json");
        Check(seenObjects.Contains(tunnelDecor.Id) && seenObjects.Contains(underpassDecor.Id),
            "Generated highway did not place wall banners and glowing sconces inside tunnels and underpasses.");
        var restarted = await loader.LoadHighwayAsync(seed);
        var spawn = restarted.Map.Spawn;
        Check(restarted.Map.Seed == seed && restarted.Map.FirstSection == initialSection && restarted.Map.Revision == initialRevision &&
                restarted.Map.DistanceAt(new Vector2(spawn.X, spawn.Y)) == 0 &&
                SameLayout(initialLayout, restarted.Map.WorldMap),
            "Restarting the same seed did not restore the initial highway window and distance.");
        count += await HighwayJunctionChecks.RunAsync(loader, graphics, gameplay);
        count += await OpposingHighwayChecks.RunAsync(loader, gameplay);
        count += await HighwayDistrictChecks.RunAsync(loader, gameplay);
        return count;

        void InspectRoadMarkings(RenderMap renderMap)
        {
            var markings = renderMap.RoadMarkings;
            Check(markings.Count == renderMap.Height + 1,
                "The shader must receive lane-marking samples at every row edge.");
            for (var y = 0; y < markings.Count; y++)
            {
                var road = map.RoadAt(y);
                if (Vector2.DistanceSquared(markings[y], new(road.Center, road.NominalHalfWidth)) > .000001f)
                    throw new Exception("The lane-marking samples disagree with the road geometry.");
            }
        }

        void RecordLaneCounts(int start)
        {
            for (var row = start; row < GeneratedHighway.WindowLength; row++)
                laneCounts.Add(map.RoadAt(row + .5f).LaneCount);
        }
    }

    private static void CheckCockpit(GeneratedHighway map, ICharacterAppearance character, RendererSettings graphics,
        GameplaySettings gameplay, Action<bool, string> check)
    {
        const float frameMilliseconds = 1000f / 60;
        var viewport = new Vector2(1280, 720);
        var keyboard = new FakeKeyboard();
        using var scene = new GameScene(map, character, keyboard, new FakeMouse(), graphics, gameplay, enableHighwayTraffic: false);
        using var hud = new ExampleHud();

        keyboard.KeyState = new() { Right = true };
        scene.Update(200);
        var parked = scene.CaptureFrame();
        check(parked.FirstPerson.WheelRotation > 0 && parked.FirstPerson.PendantRotation == 0,
            "Turning the wheel while parked should leave the cockpit pendant at rest.");
        check(parked.Hood is { } hood && hood.Elevation < parked.Elevation &&
              Vector2.Dot(parked.Position - scene.PlayerPose.Position, scene.PlayerPose.Direction) < 0 &&
              MathF.Abs(Vector2.Dot(hood.Position - scene.PlayerPose.Position, scene.PlayerPose.Direction) + hood.Scale.Y / 2 -
                  scene.Player.Settings.Length / 2) < .001f && hood.Scale.X == scene.Player.Settings.Width,
            "The hood should reach the front of the grand tourer's collision box and sit below the driver's eye.");

        var car = scene.Player;
        car.Controller.ResolveCarContact(car.Transform.Position, car.Transform.Rotation * 10);
        for (var frame = 0; frame < 12; frame++) scene.Update(frameMilliseconds);
        var turning = scene.CaptureFrame();
        check(turning.FirstPerson.PendantRotation > .03f,
            "A moving right turn should swing the pendant left.");

        var speed = MathF.Round(car.Controller.Speed * GameplaySettings.KilometersPerHourPerBlockPerSecond)
            .ToString(CultureInfo.InvariantCulture);
        hud.Update(scene, turning, viewport, 60);
        var cockpit = hud.Document.BuildFrame(viewport).Nodes;
        check(cockpit.All(node => node.Id != "speed") &&
            cockpit.Any(node => node.Id == "view.speed" && node.Label == speed + " km/h" && node.Drawing?.Shapes.Count > 0),
            "The cockpit should show live speed on the dashboard and hide the standalone speedometer.");
        var pendant = cockpit.Single(node => node.Id == "view.pendant");
        var pivot = Vector2.Transform(new(pendant.Width / 2, 0), pendant.Transform.Matrix);
        var tip = Vector2.Transform(new(pendant.Width / 2, pendant.Height), pendant.Transform.Matrix);
        check(Vector2.Distance(pivot, new(1556f / 1672 * viewport.X, 34f / 941 * viewport.Y)) < .01f && tip.X < pivot.X,
            "The swinging pendant should stay attached at the roof pivot.");

        scene.SetPaused(true);
        scene.Update(200);
        check(scene.CaptureFrame().FirstPerson.PendantRotation == turning.FirstPerson.PendantRotation,
            "Pausing should freeze the pendant.");
        scene.SetPaused(false);
        keyboard.ViewToggleRequested = true;
        scene.Update(frameMilliseconds);
        hud.Update(scene, scene.CaptureFrame(), viewport, 60);
        var chase = hud.Document.BuildFrame(viewport).Nodes;
        check(chase.Any(node => node.Id == "speed-value") && chase.All(node => node.Id != "view.speed"),
            "Switching to the chase camera should restore the standalone speedometer.");

        var y = MathF.Floor(map.Spawn.Y) + .5f;
        var wallX = (int)map.RoadAt(y).Center;
        while (map.NavigationMap.IsWalkable(wallX, (int)y)) wallX++;
        var halfLength = car.Settings.Length / 2;
        var collider = new OrientedBoxCollider(map.NavigationMap, car.Settings.Length, car.Settings.Width);
        var impact = collider.MoveAndSlide(new(wallX - halfLength - .4f, y), Vector2.UnitX, Vector2.UnitX, 0, Vector2.UnitX * 5);
        car.Transform = new() { Position = impact.Position, Rotation = impact.Direction };
        car.Controller.ResolveCarContact(impact.Position, impact.Velocity);
        car.Camera.ThirdPerson = false;
        keyboard.ActionRequested = true;
        scene.Update(0);
        var stopped = scene.CaptureFrame();
        check(impact.Collided && stopped.Hood is { } stoppedHood &&
              MathF.Abs(stoppedHood.Position.X + stoppedHood.Scale.Y / 2 - wallX) < .001f &&
              stopped.DynamicLights is [{ CastShadows: true } left, { CastShadows: true } right] &&
              left.Position.X < wallX && right.Position.X < wallX && left.Position.X > wallX - .003f &&
              right.Position.X > wallX - .003f && left.Position.Z < .5f + stoppedHood.Elevation,
            "At a front impact the hood should meet the wall and both headlight origins should stay just inside the bumper.");
    }

    private static bool SameLayout(int[][] left, int[][] right) =>
        left.Length == right.Length && left.Zip(right).All(columns => columns.First.SequenceEqual(columns.Second));
}
