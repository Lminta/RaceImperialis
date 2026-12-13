using System.Numerics;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.Input;
using WolfSlop.Engine.Sdl.UI;

internal sealed class HighwaySmokeTest(SdlSceneRenderer renderer, SdlUiRenderer ui, SdlInput input, HighwaySmokeDriver driver,
    RendererSettings settings, bool checkDayCycle) : NativeSmokeTest(renderer, ui)
{
    private const int FrameLimit = 10800;
    private const int SceneryCaptureCount = 12;
    private const string SideStreet = "side-street";

    private readonly HashSet<string> _captured = [];
    private readonly List<string> _pending = [];
    private readonly HashSet<HighwayDayPhase> _outdoorPhases = [];
    private HighwayDayPhase _lastDayPhase = HighwayDayPhase.Day;
    private (HighwayDayPhase Phase, string? Texture)? _lastSky;
    private int _columns;

    public override float FrameMilliseconds => 1000f / 30;

    public override void BeforeFrame(Wolf game, int frames)
    {
        var scene = game.Scene;
        var highway = scene.Map;
        driver.Update(scene);
        if (frames == 12) input.Keyboard.Press("KeyV");
        if (frames == 18) scene.Player.Look.Update(0, new(-250, 180), scene.Player.Settings);
        if (!checkDayCycle && frames == 70) settings.ColumnInterlaceFactor = 2;
        if (!checkDayCycle && frames == 240) settings.ColumnInterlaceFactor = 3;

        var position = scene.PlayerPose.Position;
        var y = (int)position.Y;
        var covered = IsCovered(highway.RendererMap, position);
        var row = y % GeneratedHighway.SectionLength;
        var currentSection = highway.FirstSection + y / GeneratedHighway.SectionLength;
        var nextStyle = highway.TunnelStyleAt(currentSection + 1);
        var ahead = position.Y + 24;
        Queue("tunnel", covered && row >= 8);
        Queue("tunnel-exit", covered && row >= 32);
        Queue("building", nextStyle == GeneratedHighway.TunnelStyle.Building && row >= GeneratedHighway.SectionLength - 20);
        Queue("bridge", nextStyle == GeneratedHighway.TunnelStyle.Bridge && row >= GeneratedHighway.SectionLength - 14);
        Queue("mountain", nextStyle == GeneratedHighway.TunnelStyle.Mountain && row >= GeneratedHighway.SectionLength - 20);
        Queue("bend", highway.DistanceAt(position) >= GeneratedHighway.SectionLength + 5);
        Queue("junction", highway.RampAt(ahead) is { } ramp && MathF.Abs(ramp.Center - highway.RoadAt(ahead).Center) > 13);
        Queue("oncoming", frames > 18 && scene.Traffic!.Vehicles.Any(vehicle =>
            vehicle.Driver.DirectionSign < 0 && vehicle.Car.Transform.Position.Y - position.Y is > 4 and < 9));
        if (frames > 19 && currentSection != 0 && !covered && row is >= 8 and <= 14)
        {
            var district = highway.DistrictAt(position.Y);
            if (highway.RendererMap.Sky != HighwayDaylight.For(highway.DayPhase, district).Sky)
                throw new InvalidOperationException($"The {district} skyline was not ready on leaving the tunnel.");
            Queue(district.ToString().ToLowerInvariant(), true);
        }
        if (!checkDayCycle && frames > 19 && !covered && _pending.Count == 0 && !_captured.Contains(SideStreet))
        {
            foreach (var car in highway.ParkedCars)
            {
                var towardCar = car.Position - position;
                if (towardCar.Y is < -.5f or > 1.5f || towardCar.X is < 6 or > 18) continue;
                var heading = scene.PlayerPose.Direction;
                var yaw = MathF.Atan2(heading.X * towardCar.Y - heading.Y * towardCar.X, Vector2.Dot(heading, towardCar));
                var look = scene.Player.Look;
                var sensitivity = scene.Player.Settings.MouseSensitivity;
                look.Update(0, new((look.Yaw - yaw) / sensitivity, (look.Pitch + .075f) / sensitivity), scene.Player.Settings);
                Queue(SideStreet, true);
                break;
            }
        }
        _columns = settings.ColumnInterlaceFactor;
        if (_pending.Count > 0) settings.ColumnInterlaceFactor = 1;
    }

    public override bool AfterFrame(Wolf game, int frames)
    {
        var scene = game.Scene;
        CheckSkyTransition(scene);
        if (frames == 12) Capture("highway-cockpit");
        if (frames == 18)
        {
            if (scene.CaptureFrame().Traffic.Count == 0)
                throw new InvalidOperationException("No traffic cars were available to render.");
            Capture("highway-chase");
        }
        if (frames == 19)
        {
            Capture("highway-elevated-chase");
            scene.Player.Look.Reset();
        }
        foreach (var name in _pending)
        {
            Capture("highway-" + name);
            _captured.Add(name);
            if (name == SideStreet) scene.Player.Look.Reset();
        }
        _pending.Clear();
        settings.ColumnInterlaceFactor = _columns;

        if (checkDayCycle) return CaptureDayCycle(scene, frames);
        if (scene.Map.Revision >= 5 && _captured.Count == SceneryCaptureCount)
        {
            Console.WriteLine($"PASS: SDL generated highway smoke test, {frames} frames, {scene.Map.Revision - 1} window swaps, GPU readback (driver {Driver}).");
            return true;
        }
        if (frames >= FrameLimit)
            throw new InvalidOperationException($"The highway smoke test stopped in {scene.Map.District} at " +
                $"{scene.Map.DistanceAt(scene.PlayerPose.Position):F0} blocks with {_captured.Count} of {SceneryCaptureCount} scenery captures.");
        return false;
    }

    private void Queue(string name, bool ready)
    {
        if (ready && !_captured.Contains(name)) _pending.Add(name);
    }

    private void CheckSkyTransition(GameScene scene)
    {
        var sky = (scene.Map.DayPhase, scene.Map.RendererMap.Sky?.Texture);
        if (_lastSky is { } previous && previous != sky)
        {
            var frame = scene.CaptureFrame();
            if (!IsCovered(frame.Map, scene.PlayerPose.Position) || !IsCovered(frame.Map, frame.Position) ||
                (frame.Lighting ?? frame.Map.Lighting)?.SkyBrightness != 0)
                throw new InvalidOperationException("The highway changed the sky while it was visible.");
        }
        _lastSky = sky;
    }

    private bool CaptureDayCycle(GameScene scene, int frames)
    {
        var highway = scene.Map;
        var position = scene.PlayerPose.Position;
        var covered = IsCovered(highway.RendererMap, position);
        var phase = highway.DayPhase;
        var name = phase.ToString().ToLowerInvariant();
        if (phase != _lastDayPhase)
        {
            if (!covered) throw new InvalidOperationException("The day cycle switched in open air.");
            Capture($"day-cycle-{name}-tunnel");
            Console.WriteLine($"[DAY CYCLE] Entered {name} at {highway.DistanceAt(position):F0} blocks, inside the tunnel.");
            _lastDayPhase = phase;
        }
        if (!covered && !_outdoorPhases.Contains(phase))
        {
            var eye = scene.CaptureFrame().Position;
            if (!IsCovered(highway.RendererMap, eye) && !IsCovered(highway.RendererMap, eye - new Vector2(0, 8)))
            {
                Capture($"day-cycle-{name}");
                _outdoorPhases.Add(phase);
            }
        }
        if (_outdoorPhases.Count == Enum.GetValues<HighwayDayPhase>().Length)
        {
            Console.WriteLine($"PASS: SDL day cycle smoke test, {frames} frames, {_outdoorPhases.Count} skies and " +
                $"{_outdoorPhases.Count - 1} hidden transitions (driver {Driver}).");
            return true;
        }
        if (frames >= FrameLimit)
            throw new InvalidOperationException($"The day cycle smoke test stopped in {phase} at " +
                $"{highway.DistanceAt(position):F0} blocks and {scene.Player.Controller.Speed:F1} blocks per second.");
        return false;
    }

    private static bool IsCovered(RenderMap map, Vector2 position) => map.IsCellCovered((int)position.X, (int)position.Y);
}
