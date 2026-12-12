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
        var keyboard = new FakeKeyboard();
        using var scene = new GameScene(map, loaded.Character, keyboard, new FakeMouse(),
            graphics, gameplay, enableHighwayTraffic: false);
        var textures = loaded.Character.AddTextures(map.RendererMap.Textures);

        Check(HighwayDaylight.SkyTextures.Distinct().Count() == 3 &&
            HighwayDaylight.SkyTextures.All(path => File.Exists(Path.Combine(content, path))),
            "Evening, dusk, and night need distinct skybox assets.");
        var evening = map.RendererMap;
        Check(map.DayPhase == HighwayDayPhase.Evening && evening.Sky?.Texture == HighwayDaylight.SkyTextures[0],
            "A new run needs the evening sky.");
        scene.Player.Camera.ThirdPerson = true;
        var eveningFrame = scene.CaptureFrame();
        Check(eveningFrame.VehicleLamps.Count == 0 && eveningFrame.DynamicLights.Count == 0,
            "An evening car should start with its lights off.");
        SetBrake(true);
        var daytimeBrake = scene.CaptureFrame();
        Check(daytimeBrake.VehicleLamps is [{ Emissive: 1f }] &&
              daytimeBrake.DynamicLights is [{ CastShadows: false } brakeLeft, { CastShadows: false } brakeRight] &&
              IsLampPair(brakeLeft, brakeRight, scene.Player, rear: true) &&
              brakeLeft.Intensity + brakeRight.Intensity < .4f && brakeLeft.Range < 2.5f,
            "An evening brake application should light the rear lenses without turning on the headlights.");
        SetBrake(false);
        scene.Player.Camera.ThirdPerson = false;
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
              dusk.Lights.Count == 0 && scene.CaptureFrame().DynamicLights is
              [{ CastShadows: true } frontLeft, { CastShadows: true } frontRight, var rearLeft, var rearRight] &&
              IsLampPair(frontLeft, frontRight, scene.Player, rear: false) &&
              IsLampPair(rearLeft, rearRight, scene.Player, rear: true) &&
              rearLeft.Intensity < daytimeBrake.DynamicLights[0].Intensity,
            "Dusk needs a lower sun, headlights and rear position lights while the fixed fixtures stay off.");
        scene.Player.Camera.ThirdPerson = true;
        var duskFrame = scene.CaptureFrame();
        var runningLamp = duskFrame.VehicleLamps.Single();
        Check(duskFrame.Character is { } body && runningLamp.Emissive is > 0 and < 1 &&
              runningLamp.Position == body.Position && runningLamp.Scale == body.Scale &&
              textures.Layers[runningLamp.ViewLayer(duskFrame.Position)]!.EndsWith("-lamps.png", StringComparison.Ordinal),
            "The rear position light should place a dim lens overlay on the correct chase car frame.");
        using (var traffic = new HighwayTraffic(map, gameplay.Traffic, gameplay.Car, scene.PlayerPose.Position))
        {
            var civilian = traffic.Vehicles[0].Car;
            var observer = civilian.Transform.Position;
            var spotlights = HighwayDynamicLighting.Capture(map, scene.Player, traffic, observer, 0);
            Check(spotlights.Skip(4).Take(4).ToArray() is [var leftHead, var rightHead, var leftRear, var rightRear] &&
                  IsLampPair(leftHead, rightHead, civilian, rear: false) &&
                  IsLampPair(leftRear, rightRear, civilian, rear: true),
                "Nearby traffic needs separate left and right spotlights at both ends.");
        }
        SetBrake(true);
        Check(scene.CaptureFrame().VehicleLamps is [{ Emissive: 1f }],
            "Braking at dusk should brighten the rear position lights.");
        SetBrake(false);
        Check(scene.CaptureFrame().VehicleLamps is [var released] && released.Emissive == runningLamp.Emissive,
            "Releasing the brake should restore the dim rear position lights.");
        scene.Player.Camera.ThirdPerson = false;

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

        void SetBrake(bool pressed)
        {
            keyboard.KeyState = new() { Jump = pressed };
            scene.Player.Update(1000f / 60);
        }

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

    private static bool IsLampPair(Light first, Light second, CarObject car, bool rear)
    {
        var tangent = new Vector2(car.Transform.Rotation.Y, -car.Transform.Rotation.X);
        var forward = new Vector3(car.Transform.Rotation, 0) * (rear ? -1 : 1);
        var center = (first.Position + second.Position) * .5f;
        var fromCar = center - new Vector3(car.Transform.Position, 0);
        var sideways = new Vector3(tangent, 0);
        var spread = second.Position - first.Position;
        return first.Kind == LightKind.Spot && second.Kind == LightKind.Spot &&
            Vector3.Dot(first.Direction, forward) > .98f && first.Direction == second.Direction &&
            MathF.Abs(Vector3.Dot(fromCar, sideways)) < .001f && Vector3.Dot(fromCar, forward) > car.Settings.Length * .45f &&
            center.Z > 0 && center.Z < car.Settings.Height &&
            Vector3.Dot(spread, sideways) > car.Settings.Width * .5f &&
            MathF.Abs(Vector3.Dot(spread, forward)) < .001f && MathF.Abs(spread.Z) < .001f;
    }
}
