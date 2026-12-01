using System.Numerics;
using RaceImperialis.Game;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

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
        Check(map.RendererMap.Sky is { } sky && File.Exists(Path.Combine(contentRoot, sky.Texture)),
            "The generated highway sky texture is missing.");
        Check(loaded.Character.AddTextures(textures).Layers.Values.OfType<string>()
                .All(path => File.Exists(Path.Combine(contentRoot, path))),
            "The prepared highway texture catalog references a missing texture.");

        var keyboard = new FakeKeyboard { KeyState = new() { Forward = true } };
        using var scene = new GameScene(map, loaded.Character, keyboard, new FakeMouse(), graphics, gameplay);
        using var replayScene = new GameScene(replay.Map, replay.Character, keyboard, new FakeMouse(), graphics, gameplay);
        var car = (CarObject)scene.Player;
        var navigation = map.NavigationMap;
        var impacts = 0;
        car.Controller.WorldImpact += _ => impacts++;
        Check(scene.RaceState == null && scene.Opponent == null && map.DistanceAt(car.Transform.Position) == 0,
            "A generated highway did not start as a solo drive at zero distance.");

        const float frameTime = 1000f / 60;
        var lastDistance = 0d;
        var lastSection = initialSection;
        var previousLayout = initialLayout;
        var sharedRows = GeneratedHighway.WindowLength - GeneratedHighway.SectionLength - 2;
        var windows = 0;
        for (var frame = 0; frame < 3000; frame++)
        {
            scene.Update(frameTime);
            replayScene.Update(frameTime);
            var position = car.Transform.Position;
            var distance = map.DistanceAt(position);
            if (distance < lastDistance - .001 || distance - lastDistance > gameplay.Car.Asphalt.MaxForwardSpeed / 60 + .01)
                throw new Exception("Forward progress jumped while streaming the generated highway.");
            if (position.Y < cameraMargin || position.Y > GeneratedHighway.WindowLength - cameraMargin)
                throw new Exception("The player reached the camera's draw distance from a highway window edge.");
            if (!navigation.IsWalkable((int)position.X, (int)position.Y))
                throw new Exception("The player entered a blocked cell while streaming the generated highway.");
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
            Check(map.FirstSection == replay.Map.FirstSection && SameLayout(layout, replay.Map.WorldMap),
                "Equal highway seeds diverged after streaming into a new section.");
            Check(previousLayout.Zip(layout).All(columns => columns.First
                    .Skip(GeneratedHighway.SectionLength + 1).Take(sharedRows)
                    .SequenceEqual(columns.Second.Skip(1).Take(sharedRows))),
                "The map changed scenery in the overlapping rows during a section swap.");
            previousLayout = layout;
            Check(textures.Layers.OrderBy(pair => pair.Key).SequenceEqual(renderMap.Textures.Layers.OrderBy(pair => pair.Key)),
                "Streaming changed a prepared highway texture slot.");
        }

        Check(windows >= 10 && map.Revision == initialRevision + (ulong)windows &&
                lastDistance > GeneratedHighway.WindowLength && impacts == 0,
            "The highway did not stream a long drive without unexpected revisions or seam impacts.");
        var restarted = await loader.LoadHighwayAsync(seed);
        var spawn = restarted.Map.Spawn;
        Check(restarted.Map.FirstSection == initialSection && restarted.Map.Revision == initialRevision &&
                restarted.Map.DistanceAt(new Vector2(spawn.X, spawn.Y)) == 0 &&
                SameLayout(initialLayout, restarted.Map.WorldMap),
            "Restarting the same seed did not restore the initial highway window and distance.");
        return count;
    }

    private static bool SameLayout(int[][] left, int[][] right) =>
        left.Length == right.Length && left.Zip(right).All(columns => columns.First.SequenceEqual(columns.Second));
}
