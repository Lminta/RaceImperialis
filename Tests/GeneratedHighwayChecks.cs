using System.Numerics;
using RaceImperialis.Game;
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
        graphics.RenderDistance = GeneratedHighway.MaxRenderDistance;
        var cameraMargin = graphics.RenderDistance + gameplay.Car.CameraFollowDistance;
        var loader = new GameSceneLoader(source, graphics, gameplay);
        const int seed = 1942;
        var loaded = await loader.LoadHighwayAsync(seed);
        var replay = await loader.LoadHighwayAsync(seed);
        var variation = await loader.LoadHighwayAsync(seed + 1);
        var map = loaded.Map;
        var initialLayout = map.WorldMap;
        var textures = map.RendererMap.Textures;
        var initialSection = map.FirstSection;
        var initialRevision = map.Revision;
        Check(map.Seed == seed && SameLayout(initialLayout, replay.Map.WorldMap),
            "A generated highway did not reproduce the same starting section window for the same seed.");
        Check(!SameLayout(initialLayout, variation.Map.WorldMap),
            "Changing the seed did not vary the starting highway window.");
        Check(Enumerable.Range(0, 20).Any(section => map.ObstacleAt(section) != variation.Map.ObstacleAt(section)),
            "Changing the seed did not vary generated obstacle patterns.");
        Check(map.RendererMap.Sky is { } sky && File.Exists(Path.Combine(contentRoot, sky.Texture)),
            "The generated highway sky texture is missing.");
        Check(loaded.Character.AddTextures(textures).Layers.Values.OfType<string>()
                .All(path => File.Exists(Path.Combine(contentRoot, path))),
            "The prepared highway texture catalog references a missing texture.");

        var keyboard = new HighwaySmokeDriver();
        var replayKeyboard = new HighwaySmokeDriver();
        using var scene = new GameScene(map, loaded.Character, keyboard, new FakeMouse(), graphics, gameplay, null,
            enableHighwayTraffic: false);
        using var replayScene = new GameScene(replay.Map, replay.Character, replayKeyboard, new FakeMouse(), graphics, gameplay, null,
            enableHighwayTraffic: false);
        var car = (CarObject)scene.Player;
        var navigation = map.NavigationMap;
        var collider = new OrientedBoxCollider(navigation, car.Settings.Length, car.Settings.Width);
        BoxImpact? firstImpact = null;
        car.Controller.WorldImpact += impact => firstImpact ??= impact;
        Check(scene.RaceState == null && scene.Opponent == null && map.DistanceAt(car.Transform.Position) == 0,
            "A generated highway did not start as a solo drive at zero distance.");

        var leftBend = false;
        var rightBend = false;
        var straight = false;
        var narrowest = float.PositiveInfinity;
        var widest = 0f;
        var laneCounts = new HashSet<int>();
        var obstacleLanes = new HashSet<int>();
        var obstacleTypes = new HashSet<int>();
        long? previousObstacleRow = null;
        var obstacleCount = 0;
        var centerObstaclePassed = false;
        var steepestLeft = 0f;
        var steepestRight = 0f;
        var previousMarkings = map.RendererMap.RoadMarkings;
        var previousOpposing = map.RendererMap.OpposingRoadMarkings;
        InspectRoadMarkings(map.RendererMap);
        var sectionsPerWindow = GeneratedHighway.WindowLength / GeneratedHighway.SectionLength;
        for (var section = 0; section < sectionsPerWindow; section++)
            InspectSection(initialLayout, initialSection + section);

        const float frameTime = 1000f / 60;
        var lastDistance = 0d;
        var lastSection = initialSection;
        var previousLayout = initialLayout;
        var sharedRows = GeneratedHighway.WindowLength - GeneratedHighway.SectionLength - 2;
        var windows = 0;
        for (var frame = 0; frame < 3000; frame++)
        {
            keyboard.Update(scene);
            replayKeyboard.Update(replayScene);
            scene.Update(frameTime);
            replayScene.Update(frameTime);
            var position = car.Transform.Position;
            var distance = map.DistanceAt(position);
            if (firstImpact is { } impact)
                throw new Exception($"The highway driver hit tile ({impact.CellX}, {impact.CellY}) at distance {distance:F1}.");
            if (distance < lastDistance - .001 || distance - lastDistance > gameplay.Car.Asphalt.MaxForwardSpeed / 60 + .01)
                throw new Exception("Forward progress jumped while streaming the generated highway.");
            if (position.Y < cameraMargin || position.Y > GeneratedHighway.WindowLength - cameraMargin)
                throw new Exception("The player reached the camera's draw distance from a highway window edge.");
            if (!collider.CanOccupy(position, car.Transform.Rotation))
                throw new Exception("The player entered a blocked footprint while streaming the generated highway.");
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
                    ReferenceEquals(map.NavigationMap, navigation),
                "Streaming replaced the navigation binding or changed the highway window capacity.");
            var layout = map.WorldMap;
            Check(map.FirstSection == replay.Map.FirstSection && SameLayout(layout, replay.Map.WorldMap) &&
                    position == replayScene.Player.Transform.Position && car.Transform.Rotation == replayScene.Player.Transform.Rotation,
                "Equal highway seeds or their scripted drives diverged after streaming into a new section.");
            Check(previousLayout.Zip(layout).All(columns => columns.First
                    .Skip(GeneratedHighway.SectionLength + 1).Take(sharedRows)
                    .SequenceEqual(columns.Second.Skip(1).Take(sharedRows))),
                "The map changed scenery in the overlapping rows during a section swap.");
            previousLayout = layout;
            InspectSection(layout, map.FirstSection + sectionsPerWindow - 1);
            InspectRoadMarkings(renderMap);
            Check(previousMarkings.Skip(GeneratedHighway.SectionLength)
                    .SequenceEqual(renderMap.RoadMarkings.Take(previousMarkings.Count - GeneratedHighway.SectionLength)),
                "Lane markings moved in the overlapping rows during a section swap.");
            Check(previousOpposing.Skip(GeneratedHighway.SectionLength)
                    .SequenceEqual(renderMap.OpposingRoadMarkings.Take(previousOpposing.Count - GeneratedHighway.SectionLength)),
                "Opposing markings moved across a streaming seam.");
            previousMarkings = renderMap.RoadMarkings;
            previousOpposing = renderMap.OpposingRoadMarkings;
            Check(textures.Layers.OrderBy(pair => pair.Key).SequenceEqual(renderMap.Textures.Layers.OrderBy(pair => pair.Key)),
                "Streaming changed a prepared highway texture slot.");
        }

        Check(windows >= 10 && map.Revision == initialRevision + (ulong)windows &&
                lastDistance > GeneratedHighway.WindowLength && centerObstaclePassed,
            "The highway did not stream a long drive without unexpected revisions or seam impacts.");
        Check(leftBend && rightBend && straight && MathF.Abs(narrowest - GeneratedHighway.LaneWidth) < .001f &&
                MathF.Abs(widest - 2 * GeneratedHighway.LaneWidth) < .001f,
            "The generated route did not contain both bend directions, straights, constrictions, and widenings.");
        var turnSlope = MathF.Tan(40 * MathF.PI / 180);
        Check(laneCounts.SetEquals([2, 3, 4]), "Generated highways did not vary between two, three, and four lanes.");
        Check(steepestLeft >= turnSlope && steepestRight >= turnSlope,
            "The lane markings did not follow steep turns in both directions.");
        Check(obstacleCount >= 6 && obstacleLanes.Count > 1 && obstacleTypes.Count > 1,
            "The generated road obstacles did not vary in both lanes and physical tile types.");
        var restarted = await loader.LoadHighwayAsync(seed);
        var spawn = restarted.Map.Spawn;
        Check(restarted.Map.FirstSection == initialSection && restarted.Map.Revision == initialRevision &&
                restarted.Map.DistanceAt(new Vector2(spawn.X, spawn.Y)) == 0 &&
                SameLayout(initialLayout, restarted.Map.WorldMap),
            "Restarting the same seed did not restore the initial highway window and distance.");
        count += await HighwayJunctionChecks.RunAsync(loader, graphics, gameplay);
        count += await OpposingHighwayChecks.RunAsync(loader, gameplay);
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
                if (y == 0) continue;
                var slope = markings[y].X - markings[y - 1].X;
                steepestRight = MathF.Max(steepestRight, slope);
                steepestLeft = MathF.Max(steepestLeft, -slope);
            }
        }

        void InspectSection(int[][] layout, long section)
        {
            var start = (int)(section - map.FirstSection) * GeneratedHighway.SectionLength;
            var entrance = map.RoadAt(start + .5f);
            var exit = map.RoadAt(start + GeneratedHighway.SectionLength - .5f);
            laneCounts.Add(entrance.LaneCount);
            laneCounts.Add(exit.LaneCount);
            var lateralShift = exit.Center - entrance.Center;
            leftBend |= lateralShift < -1;
            rightBend |= lateralShift > 1;
            straight |= MathF.Abs(lateralShift) < .1f;
            for (var row = 0; row < GeneratedHighway.SectionLength; row++)
            {
                var tileRow = start + row;
                var road = map.RoadAt(tileRow + .5f);
                narrowest = MathF.Min(narrowest, road.NominalHalfWidth);
                widest = MathF.Max(widest, road.NominalHalfWidth);
                if (tileRow == 0 || tileRow == GeneratedHighway.WindowLength - 1) continue;
                var next = map.RoadAt(tileRow + .51f);
                var previous = map.RoadAt(tileRow + .49f);
                var slope = (next.Center - next.NominalHalfWidth) - (previous.Center - previous.NominalHalfWidth);
                var normalScale = MathF.Sqrt(1 + MathF.Pow(slope / .02f, 2));
                for (var lane = GeneratedHighway.FirstLane; lane + 1 < GeneratedHighway.FirstLane + road.LaneCount; lane++)
                {
                    var width = (road.LaneCenter(lane + 1) - road.LaneCenter(lane)) / normalScale;
                    if (MathF.Abs(width - GeneratedHighway.LaneWidth) > .01f)
                        throw new Exception("Lane spacing changed across a bend or width transition.");
                }
                if (road.LaneCount < GeneratedHighway.MaxLanes &&
                    road.WidthOfLane(GeneratedHighway.FirstLane + road.LaneCount) >= GeneratedHighway.MinimumMergeLaneWidth)
                    throw new Exception("A full-width lane was left in the taper shoulder.");
                var columns = Enumerable.Range(0, layout.Length).Where(x => navigation.IsWalkable(x, tileRow));
                var left = columns.First();
                var right = columns.Last();
                var opposing = map.OpposingRoadAt(tileRow + .5f);
                var ramp = map.RampAt(tileRow + .5f) ?? road;
                var opposingRamp = map.OpposingRampAt(tileRow + .5f) ?? opposing;
                var expectedLeft = MathF.Min(MathF.Min(road.Center - road.HalfWidth, ramp.Center - ramp.HalfWidth),
                    MathF.Min(opposing.Center - opposing.HalfWidth, opposingRamp.Center - opposingRamp.HalfWidth));
                var expectedRight = MathF.Max(MathF.Max(road.Center + road.HalfWidth, ramp.Center + ramp.HalfWidth),
                    MathF.Max(opposing.Center + opposing.HalfWidth, opposingRamp.Center + opposingRamp.HalfWidth));
                if (MathF.Abs(left + .5f - expectedLeft + GeneratedHighway.WallClearance) > .51f ||
                    MathF.Abs(right + .5f - expectedRight - GeneratedHighway.WallClearance) > .51f)
                    throw new Exception("The compiled highway boundaries disagree with the generated carriageways.");
            }
            if (MathF.Abs(entrance.NominalHalfWidth - exit.NominalHalfWidth) > .1f)
                Check(MathF.Abs(entrance.LaneCenter(GeneratedHighway.FirstLane) -
                        exit.LaneCenter(GeneratedHighway.FirstLane)) < .01f,
                    "The continuing lane shifted sideways during a width transition.");
            if (start > 0)
            {
                var before = map.RoadAt(start - .01f);
                var after = map.RoadAt(start + .01f);
                Check(MathF.Abs(before.Center - after.Center) < .05f && MathF.Abs(before.HalfWidth - after.HalfWidth) < .05f,
                    "The road center or width jumped at an internal section join.");
            }
            if (map.ObstacleAt(section) is not { } obstacle) return;

            var globalRow = section * GeneratedHighway.SectionLength + obstacle.Row;
            Check(previousObstacleRow == null || globalRow - previousObstacleRow >= 44,
                "Generated obstacle groups did not leave enough room to steer between them.");
            previousObstacleRow = globalRow;
            obstacleCount++;
            obstacleLanes.Add(obstacle.Lane);
            obstacleTypes.Add(obstacle.ObjectId);
            for (var row = start + obstacle.Row; row <= start + obstacle.Row; row++)
            {
                var y = row + .5f;
                var road = map.RoadAt(y);
                var blocked = Enumerable.Range(0, layout.Length).Where(x => layout[x][row] == obstacle.ObjectId).ToArray();
                Check(blocked.Length > 0 && blocked.All(x => !navigation.IsWalkable(x, row) &&
                        !collider.CanOccupy(new(x + .5f, y), Vector2.UnitY)),
                    "A generated obstacle tile did not block a car.");
                Check(obstacle.Lane >= GeneratedHighway.FirstLane &&
                        obstacle.Lane < GeneratedHighway.FirstLane + road.LaneCount,
                    "An obstacle was placed in a lane that does not exist.");
                for (var lane = GeneratedHighway.FirstLane; lane < GeneratedHighway.FirstLane + road.LaneCount; lane++)
                {
                    if (lane == obstacle.Lane) continue;
                    var laneX = road.LaneCenter(lane);
                    Check(collider.CanOccupy(new(laneX, y), Vector2.UnitY),
                        "A generated obstacle blocked another lane's car-sized passage.");
                }
            }
        }
    }

    private static bool SameLayout(int[][] left, int[][] right) =>
        left.Length == right.Length && left.Zip(right).All(columns => columns.First.SequenceEqual(columns.Second));
}
