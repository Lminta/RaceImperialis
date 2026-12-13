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
        var gameplay = new GameplaySettings { DayCycle = new() { DaySeconds = 3, EveningSeconds = 2, DuskSeconds = 1, TimeScale = 4 } };
        var sections = GeneratedHighway.WindowLength / GeneratedHighway.SectionLength;
        const int seed = 42;
        var loader = new GameSceneLoader(assets, graphics, gameplay);
        var loaded = await loader.LoadHighwayAsync(seed);
        var map = loaded.Map;
        var keyboard = new FakeKeyboard();
        using var scene = new GameScene(map, loaded.Character, keyboard, new FakeMouse(),
            graphics, gameplay, enableHighwayTraffic: false);
        var textures = loaded.Character.AddTextures(map.RendererMap.Textures);

        Check(HighwayDaylight.SkyTextures.Distinct().Count() == 6 &&
            HighwayDaylight.SkyTextures.All(path => File.Exists(Path.Combine(content, path))),
            "The four capital skies and two district panoramas need distinct skybox assets.");
        var day = map.RendererMap;
        Check(map.DayPhase == HighwayDayPhase.Day && day.Sky?.Texture == HighwayDaylight.SkyTextures[0] &&
              day.Lighting?.Directional is { Direction.Z: < -.9f, CastShadows: true, SkyVisibleOnly: true },
            "A new run should start at noon with a high sun and short shadows.");
        scene.Player.Camera.ThirdPerson = true;
        var dayFrame = scene.CaptureFrame();
        Check(dayFrame.VehicleLamps.Count == 0 && dayFrame.DynamicLights.Count == 0,
            "A daytime car should start with its lights off.");
        SetBrake(true);
        var daytimeBrake = scene.CaptureFrame();
        Check(daytimeBrake.VehicleLamps is [{ Emissive: 1f }] &&
              daytimeBrake.DynamicLights is [{ CastShadows: false } brakeLeft, { CastShadows: false } brakeRight] &&
              IsLampPair(brakeLeft, brakeRight, scene.Player, rear: true) &&
              brakeLeft.Intensity + brakeRight.Intensity < .4f && brakeLeft.Range < 2.5f,
            "A daytime brake application should light the rear lenses without turning on the headlights.");
        SetBrake(false);
        scene.Player.Camera.ThirdPerson = false;
        var firstUnloaded = map.FirstSection + sections;
        var futureStyles = Enumerable.Range(0, 24).Select(i => map.TunnelStyleAt(firstUnloaded + i)).ToArray();
        scene.SetPaused(true);
        scene.Update(250);
        scene.Update(250);
        scene.SetPaused(false);
        scene.Update(250);
        scene.Update(250);
        Check(futureStyles.SequenceEqual(Enumerable.Range(0, 24).Select(i => map.TunnelStyleAt(firstUnloaded + i))),
            "The daytime clock advanced while paused or ignored the configured duration.");
        scene.Update(250);
        Check(ReferenceEquals(day, map.RendererMap),
            "A due transition altered the existing highway window or sky while outdoors.");
        var evening = ReachTransition(HighwayDayPhase.Day, HighwayDayPhase.Evening);
        var noonLighting = day.Lighting!.Value;
        Check(evening.Sky == HighwayDaylight.For(HighwayDayPhase.Evening, map.District).Sky &&
              evening.Lighting is { Directional: { } lowerSun } eveningLighting &&
              noonLighting.Directional is { } noonSun && noonSun.Intensity > lowerSun.Intensity &&
              MathF.Abs(noonSun.Direction.Z) > MathF.Abs(lowerSun.Direction.Z) &&
              noonLighting.Ambient.Intensity > eveningLighting.Ambient.Intensity &&
              !map.VehicleRunningLightsOn && evening.Lights.Count == 0,
            "Evening should follow a brighter noon with a lower sun and the running lights still off.");

        scene.Update(250);
        Check(Enumerable.Range(0, 24).All(i => !IsLongTunnel(map.FirstSection + sections + i)),
            "The evening timer started before the noon tunnel swap.");
        scene.Update(250);
        var dusk = ReachTransition(HighwayDayPhase.Evening, HighwayDayPhase.Dusk);
        Check(dusk.Sky == HighwayDaylight.For(HighwayDayPhase.Dusk, map.District).Sky &&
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

        Check(Enumerable.Range(0, 24).All(i => !IsLongTunnel(map.FirstSection + sections + i)),
            "The dusk timer started before the evening tunnel swap.");
        scene.Update(250);
        var night = ReachTransition(HighwayDayPhase.Dusk, HighwayDayPhase.Night);
        Check(night.Sky == HighwayDaylight.For(HighwayDayPhase.Night, map.District).Sky &&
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
        Check(restarted.Map.DayPhase == HighwayDayPhase.Day && restarted.Map.RendererMap.Sky == day.Sky,
            "Restarting did not restore the daytime phase.");

        var reversed = await loader.LoadHighwayAsync(seed);
        var reverseMap = reversed.Map;
        const double daytimeDue = .75;
        Check(!reverseMap.UpdateDayCycle(daytimeDue, -1), "A reverse transition fired before entering its tunnel.");
        for (var i = 0; i < 24 && reverseMap.DayPhase == HighwayDayPhase.Day; i++)
        {
            var y = 126f;
            var position = new Vector2(reverseMap.RoadAt(y).Center, y);
            reverseMap.TryAdvance(ref position);
            reverseMap.TryCompleteSkyTransitions(daytimeDue, position, position);
        }
        Check(reverseMap.DayPhase == HighwayDayPhase.Evening,
            "The generator did not provide a hidden transition when travelling back down the highway.");

        var rerouted = (await loader.LoadHighwayAsync(seed)).Map;
        Check(!rerouted.UpdateDayCycle(daytimeDue, 1), "The first reservation changed the sky immediately.");
        var missedTunnel = false;
        for (var i = 0; i < 48 && rerouted.DayPhase == HighwayDayPhase.Day; i++)
        {
            const float y = 126;
            var position = new Vector2(rerouted.RoadAt(y).Center, y);
            rerouted.TryAdvance(ref position);
            if (!rerouted.UpdateDayCycle(daytimeDue, -1)) continue;

            if (!missedTunnel)
            {
                rerouted.TryCompleteSkyTransitions(daytimeDue, position, new Vector2(-1));
                Check(rerouted.DayPhase == HighwayDayPhase.Day, "The sky switched while the camera was outside the tunnel.");
                missedTunnel = true;
            }
            else
            {
                rerouted.TryCompleteSkyTransitions(daytimeDue, position, position);
            }
        }
        Check(missedTunnel && rerouted.DayPhase == HighwayDayPhase.Evening && rerouted.RendererMap.Lighting?.SkyBrightness == 0,
            "The day cycle failed to find a new transition after reversing and missing a tunnel.");

        await CheckDistrictConnector(13);
        await CheckDistrictConnector(-13);
        return count;

        async Task CheckDistrictConnector(int connector)
        {
            var districtMap = (await loader.LoadHighwayAsync(seed)).Map;
            var direction = Math.Sign(connector);
            const int length = GeneratedHighway.SectionLength;
            while (districtMap.FirstSection != connector - 3)
            {
                var y = direction > 0 ? 194f : 126f;
                var position = new Vector2(districtMap.RoadAt(y).Center, y);
                districtMap.TryAdvance(ref position);
            }

            var capital = districtMap.RendererMap.Sky;
            var foundry = HighwayDaylight.For(HighwayDayPhase.Day, HighwayDistrict.Industrial).Sky;
            var approach = PositionAt(connector - direction, 24);
            var exit = Enumerable.Range(1, 3).SelectMany(section => Enumerable.Range(1, length - 2)
                .Select(row => PositionAt(connector + direction * section, row)))
                .First(position => !Covered(position));

            districtMap.UpdateDistrict(exit.Y);
            districtMap.TryCompleteSkyTransitions(0, exit, exit);
            Check(districtMap.District == HighwayDistrict.Industrial && districtMap.RendererMap.Sky == capital,
                "Crossing the district boundary outdoors should preserve the current sky.");

            var center = PositionAt(connector, direction > 0 ? 27 : 21);
            var portal = PositionAt(connector, direction > 0 ? 5 : 43);
            Check(districtMap.UpdateDistrict(center.Y) && Covered(center) && Covered(portal) &&
                  districtMap.DistrictSkyLighting(center)?.SkyBrightness == 0 && districtMap.DistrictSkyLighting(approach) == null,
                "A district connector should have an enclosed center where the sky fades fully out.");
            districtMap.TryCompleteSkyTransitions(0, center, portal);
            Check(districtMap.RendererMap.Sky == capital, "The district sky changed while the camera could still see the portal.");
            districtMap.TryCompleteSkyTransitions(0, center, center);
            Check(districtMap.RendererMap.Sky == foundry && districtMap.DayPhase == HighwayDayPhase.Day,
                "The district connector did not switch to the foundry sky independently of the clock.");

            var returnCenter = PositionAt(connector, direction > 0 ? 21 : 27);
            Check(districtMap.UpdateDistrict(returnCenter.Y), "Backtracking should queue the original district sky inside the connector.");
            districtMap.TryCompleteSkyTransitions(0, returnCenter, returnCenter);
            Check(districtMap.RendererMap.Sky == capital, "The connector did not restore the capital sky on the way back.");

            Vector2 PositionAt(int section, int row)
            {
                var y = (section - districtMap.FirstSection) * length + row;
                return new(districtMap.RoadAt(y).Center, y);
            }

            bool Covered(Vector2 position) => districtMap.RendererMap.IsCellCovered((int)position.X, (int)position.Y);
        }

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
