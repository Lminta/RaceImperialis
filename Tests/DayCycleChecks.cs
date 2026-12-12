using System.Numerics;
using RaceImperialis.Game;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

internal static class DayCycleChecks
{
    public static async Task<int> RunAsync(string root)
    {
        var count = 0;
        void Check(bool value, string message)
        {
            count++;
            if (!value) throw new Exception(message);
        }

        var content = Path.Combine(root, "RaceImperialis", "Content");
        var assets = new DirectoryAssetSource(content);
        var graphics = new RendererSettings();
        var gameplay = new GameplaySettings { DayCycle = new() { EveningSeconds = 2, DuskSeconds = 2, TimeScale = 4 } };
        var sections = GeneratedHighway.WindowLength / GeneratedHighway.SectionLength;
        const int seed = 42;
        var loader = new GameSceneLoader(assets, graphics, gameplay);
        var loaded = await loader.LoadHighwayAsync(seed);
        var map = loaded.Map;
        using var scene = new GameScene(map, loaded.Character, new FakeKeyboard(), new FakeMouse(),
            graphics, gameplay, enableHighwayTraffic: false);

        Check(HighwayDaylight.SkyTextures.Distinct().Count() == 3 &&
            HighwayDaylight.SkyTextures.All(path => File.Exists(Path.Combine(content, path))),
            "Evening, dusk, and night need distinct skybox assets.");
        var evening = map.RendererMap;
        Check(map.DayPhase == HighwayDayPhase.Evening && evening.Sky?.Texture == HighwayDaylight.SkyTextures[0],
            "A new run needs the evening sky.");
        var firstUnloaded = map.FirstSection + sections;
        var futureStyles = Enumerable.Range(0, 24).Select(i => map.TunnelStyleAt(firstUnloaded + i)).ToArray();
        scene.SetPaused(true);
        scene.Update(250);
        scene.Update(250);
        scene.SetPaused(false);
        scene.Update(250);
        Check(futureStyles.SequenceEqual(Enumerable.Range(0, 24).Select(i => map.TunnelStyleAt(firstUnloaded + i))),
            "The evening clock advanced while paused or ignored the configured time scale.");
        scene.Update(250);
        Check(ReferenceEquals(evening, map.RendererMap),
            "A due transition altered the existing highway window or sky while outdoors.");
        var dusk = ReachTransition(HighwayDayPhase.Evening, HighwayDayPhase.Dusk);
        Check(dusk.Sky?.Texture == HighwayDaylight.SkyTextures[1] &&
              dusk.Lighting?.Directional is { CastShadows: true } duskSun &&
              evening.Lighting?.Directional is { } eveningSun &&
              MathF.Abs(duskSun.Direction.Z) < MathF.Abs(eveningSun.Direction.Z) &&
              dusk.Lights.Count == 0 && scene.CaptureFrame().DynamicLights.Count == 0,
            "Dusk needs a lower shadow-casting sun and the dusk sky with artificial lights off.");

        scene.Update(250);
        Check(Enumerable.Range(0, 24).All(i => !IsLongTunnel(map.FirstSection + sections + i)),
            "The dusk timer started ticking before the first tunnel swap.");
        scene.Update(250);
        var night = ReachTransition(HighwayDayPhase.Dusk, HighwayDayPhase.Night);
        Check(night.Sky?.Texture == HighwayDaylight.SkyTextures[2] &&
              night.Lighting is { Directional: null } nightLight &&
              nightLight.Ambient.Intensity < dusk.Lighting!.Value.Ambient.Intensity &&
              night.Lights.Any(light => light.Kind == LightKind.Point) &&
              night.Lights.Any(light => light.Kind == LightKind.Area) &&
              scene.CaptureFrame().DynamicLights.Count(light => light.Kind == LightKind.Spot && light.CastShadows) == 2,
            "Night needs the night sky, dim ambient, tunnel lighting and headlights without a sun.");

        for (var i = 0; i < sections; i++) MoveWindow(1);
        Check(map.DayPhase == HighwayDayPhase.Night && map.RendererMap.Lights.Any(light => light.Kind == LightKind.Spot),
            "Night did not persist through later streaming or turn on streetlamps.");
        var restarted = await loader.LoadHighwayAsync(seed);
        Check(restarted.Map.DayPhase == HighwayDayPhase.Evening && restarted.Map.RendererMap.Sky == evening.Sky,
            "Restarting did not restore the evening phase.");

        var reversed = await loader.LoadHighwayAsync(seed);
        var reverseMap = reversed.Map;
        Check(!reverseMap.UpdateDayCycle(.5, -1), "A reverse transition fired before entering its tunnel.");
        for (var i = 0; i < 24 && reverseMap.DayPhase == HighwayDayPhase.Evening; i++)
        {
            var y = 126f;
            var position = new Vector2(reverseMap.RoadAt(y).Center, y);
            reverseMap.TryAdvance(ref position);
            reverseMap.TryCompleteDayTransition(.5, position, position);
        }
        Check(reverseMap.DayPhase == HighwayDayPhase.Dusk,
            "The generator did not provide a hidden transition when travelling back down the highway.");

        var rerouted = (await loader.LoadHighwayAsync(seed)).Map;
        Check(!rerouted.UpdateDayCycle(.5, 1), "The first reservation changed the sky immediately.");
        var missedTunnel = false;
        for (var i = 0; i < 48 && rerouted.DayPhase == HighwayDayPhase.Evening; i++)
        {
            const float y = 126;
            var position = new Vector2(rerouted.RoadAt(y).Center, y);
            rerouted.TryAdvance(ref position);
            if (!rerouted.UpdateDayCycle(.5, -1)) continue;

            if (!missedTunnel)
            {
                rerouted.TryCompleteDayTransition(.5, position, new Vector2(-1));
                Check(rerouted.DayPhase == HighwayDayPhase.Evening, "The sky switched while the camera was outside the tunnel.");
                missedTunnel = true;
            }
            else
            {
                rerouted.TryCompleteDayTransition(.5, position, position);
            }
        }
        Check(missedTunnel && rerouted.DayPhase == HighwayDayPhase.Dusk && rerouted.RendererMap.Lighting?.SkyBrightness == 0,
            "The day cycle failed to find a new transition after reversing and missing a tunnel.");
        return count;

        bool IsLongTunnel(long first) =>
            Enumerable.Range(0, sections).All(i => map.TunnelStyleAt(first + i) == GeneratedHighway.TunnelStyle.Mountain);

        void MoveWindow(int direction)
        {
            float y = direction > 0 ? 194 : 126;
            scene.Player.Transform = scene.Player.Transform with { Position = new(map.RoadAt(y).Center, y) };
            scene.Update(0);
        }

        RenderMap ReachTransition(HighwayDayPhase before, HighwayDayPhase after)
        {
            var unloaded = map.FirstSection + sections;
            var reserved = Enumerable.Range(0, 24).Select(i => unloaded + i).FirstOrDefault(IsLongTunnel, long.MinValue);
            Check(reserved != long.MinValue, "The track did not reserve a long tunnel ahead.");
            while (map.FirstSection < reserved)
            {
                Check(map.DayPhase == before, "The sky changed while a portal was still in the loaded highway.");
                MoveWindow(1);
            }
            Check(map.DayPhase == after && map.FirstSection == reserved,
                "The sky did not swap when the long tunnel filled the highway window.");
            var renderMap = map.RendererMap;
            Check(Enumerable.Range(1, renderMap.Height - 2).All(y =>
                    renderMap.IsCellCovered((int)map.RoadAt(y).Center, y) && map.RampAt(y) == null) &&
                  renderMap.Lighting?.SkyBrightness == 0,
                "The transition tunnel needs a continuous roof, no ramp exits and a hidden sky.");
            return renderMap;
        }
    }
}
