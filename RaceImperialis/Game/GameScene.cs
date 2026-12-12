using System.Numerics;
using WolfSlop.Engine.Core;
using WolfSlop.Engine.Input;
using WolfSlop.Engine.Actors;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Audio;

namespace RaceImperialis.Game;

public readonly record struct PlayerPose(Vector2 Position, Vector2 Direction);
public readonly record struct DrivingViewState(bool ThirdPerson, bool Paused, float SteeringAngle, float Speed, float CameraYaw);

/// <summary>Owns simulation objects for one map. Window and GPU lifetimes belong to the host.</summary>
public sealed class GameScene : IScene
{
    private readonly IKeyboardInput _input;
    private bool _disposed;
    private float _aspectRatio;
    private readonly CarSfxState[] _audioCars = new CarSfxState[1];
    private readonly List<SfxImpact> _audioImpacts = [];
    private double _sceneClockSeconds;

    public GeneratedHighway Map { get; }
    public CarObject Player { get; }
    public ICharacterAppearance Character { get; }
    internal HighwayTraffic? Traffic { get; }
    public bool Paused { get; private set; }
    public DrivingViewState DrivingState =>
        new(Player.Camera.ThirdPerson, Paused, Player.Controller.SteeringAngle, Player.Controller.Speed, Player.Look.Yaw);
    public PlayerPose PlayerPose => new(Player.Transform.Position, Player.Transform.Rotation);

    public GameScene(GeneratedHighway map, ICharacterAppearance character, IKeyboardInput input, IMouseInput mouse,
        RendererSettings settings, GameplaySettings? gameplay = null)
        : this(map, character, input, mouse, settings, gameplay, enableHighwayTraffic: true)
    {
    }

    internal GameScene(GeneratedHighway map, ICharacterAppearance character, IKeyboardInput input, IMouseInput mouse,
        RendererSettings settings, GameplaySettings? gameplay, bool enableHighwayTraffic)
    {
        _aspectRatio = (float)settings.Width / settings.Height;
        gameplay ??= new();
        Map = map;
        Character = character;
        _input = input;
        var start = map.Spawn;
        var direction = Vector2.Normalize(new(start.DirectionX, start.DirectionY));
        Player = new CarObject(input, mouse, map.NavigationMap, gameplay.Car, gameplay.CameraShake)
        {
            Transform = new Transform { Position = new(start.X, start.Y), Rotation = direction }
        };
        Player.Camera.Plane = new Vector2(direction.Y, -direction.X) * settings.CameraPlaneScale;
        if (enableHighwayTraffic && character is HighwayCarAppearance highwayCar)
            Traffic = new(map, highwayCar.TrafficSettings, Player.Transform.Position);
        Player.Controller.WorldImpact += impact =>
        {
            if (_audioImpacts.Count < 64)
                _audioImpacts.Add(new(0, impact.Position, Map.GetImpactMaterial(impact.CellX, impact.CellY), impact.Speed));
        };
    }

    public void ApplyGraphicsSettings(RendererSettings settings)
    {
        settings.Validate();
        _aspectRatio = settings.AR;
        var direction = Player.Transform.Rotation;
        Player.Camera.Plane = new Vector2(direction.Y, -direction.X) * settings.CameraPlaneScale;
    }

    public SfxFrame CaptureAudioFrame(ExampleRenderFrame frame, bool active, float seconds)
    {
        var controller = Player.Controller;
        _audioCars[0] = new(0, Player.Transform.Position, controller.Speed, Player.Settings.Asphalt.MaxForwardSpeed,
            controller.Throttle, controller.Acceleration, controller.Braking, controller.OnMud,
            Player.Settings.OffRoad.MaxForwardSpeed);
        return new(frame.Position, frame.Direction, _audioCars, _audioImpacts, active, seconds);
    }

    public void SetPaused(bool paused)
    {
        if (Paused == paused) return;
        Paused = paused;
        Player.Controller.ResetTiming();
        Traffic?.ResetTiming();
    }

    public void Update(float deltaMilliseconds)
    {
        _audioImpacts.Clear();
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Paused) return;
        if (float.IsFinite(deltaMilliseconds) && deltaMilliseconds > 0)
            _sceneClockSeconds += Math.Clamp(deltaMilliseconds, 0, 250) / 1000.0;
        var pose = Player.Transform;
        var position = pose.Position;
        if (Map.TryAdvance(ref position))
        {
            Player.Transform = pose with { Position = position };
            Traffic?.Translate(position.Y - pose.Position.Y);
        }
        if (Traffic != null)
            Traffic.Update(Player, deltaMilliseconds, _audioImpacts);
        else
            Player.Update(deltaMilliseconds);
        if (Map.UpdateDayCycle(_sceneClockSeconds, Player.Controller.Velocity.Y))
        {
            var view = Player.Look.View(Player.Transform, Player.Camera.ThirdPerson, Map.RendererMap, Player.Settings);
            Map.TryCompleteDayTransition(_sceneClockSeconds, Player.Transform.Position, view.Position);
        }
        _input.ConsumeAction();
    }

    public ExampleRenderFrame CaptureFrame()
    {
        var camera = Player.Camera;
        var map = Map.RendererMap;
        var car = Player;
        var carView = car.Look.View(car.Transform, camera.ThirdPerson, map, car.Settings);
        var shake = car.Look.Shake;
        var direction = car.Look.Direction(car.Transform);
        var cosine = MathF.Cos(shake.X);
        var sine = MathF.Sin(shake.X);
        direction = new(direction.X * cosine - direction.Y * sine, direction.X * sine + direction.Y * cosine);
        var plane = new Vector2(direction.Y, -direction.X) * camera.Plane.Length();
        var highwayAppearance = Character as HighwayCarAppearance;
        Sprite? sprite = camera.ThirdPerson && carView.Distance > .35f
            ? highwayAppearance?.CreatePlayerSprite(car, carView) ?? Character.CreateSprite(car, carView.Position)
            : null;
        return new(carView.Position, direction, plane, map, car.Look.Pitch + shake.Y, carView.Elevation, sprite)
        {
            AspectRatio = _aspectRatio,
            PlayerShadow = sprite != null ? highwayAppearance?.CreatePlayerShadow(car) : null,
            Traffic = Traffic != null && highwayAppearance != null
                ? Traffic.Vehicles.Select(vehicle => highwayAppearance.CreateTrafficSprite(vehicle, carView.Position)).ToArray() : [],
            DynamicLights = BuildDynamicLights(car, carView.Position),
            FirstPerson = camera.ThirdPerson ? default : new(FirstPersonViewKind.Cockpit,
                -Math.Clamp(car.Controller.SteeringAngle / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1)
                    * car.Settings.SteeringWheelDegrees * MathF.PI / 180)
        };
    }

    private Light[] BuildDynamicLights(CarObject playerCar, Vector2 observer)
    {
        if (!Map.ArtificialLightsOn) return [];
        var lights = new List<Light>(24);

        // Player car twin headlights (spotlights with real 2D DDA shadows) and brake/tail glow (point).
        var forward = playerCar.Transform.Rotation;
        if (forward.LengthSquared() > 1e-6f)
        {
            forward = Vector2.Normalize(forward);
            var right = new Vector2(forward.Y, -forward.X);
            var pos = playerCar.Transform.Position;
            var front = pos + forward * (playerCar.Settings.Length * 0.48f);
            var lateral = right * (playerCar.Settings.Width * 0.30f);
            var beamDir = new Vector3(forward.X, forward.Y, -0.07f);
            var headlightColor = new Vector3(1.0f, 0.96f, 0.84f);
            lights.Add(Light.Spot(new(front - lateral, 0.28f), beamDir, headlightColor, 2.55f, 28f, 15f, 36f, castShadows: true, falloffRadius: 3.4f));
            lights.Add(Light.Spot(new(front + lateral, 0.28f), beamDir, headlightColor, 2.55f, 28f, 15f, 36f, castShadows: true, falloffRadius: 3.4f));

            var rear = pos - forward * (playerCar.Settings.Length * 0.52f);
            var braking = Math.Clamp(playerCar.Controller.Braking, 0f, 1f);
            lights.Add(Light.Spot(
                new(rear, 0.26f),
                new(-forward.X, -forward.Y, -0.25f),
                new(1.0f, 0.12f, 0.06f),
                float.Lerp(0.85f, 2.1f, braking),
                float.Lerp(4.2f, 7.0f, braking),
                38f,
                74f,
                castShadows: false,
                falloffRadius: 0.95f));
        }

        // Nearby traffic car headlights and taillights.
        if (Traffic != null)
        {
            var nearby = Traffic.Vehicles
                .Select(v => (Vehicle: v, DistSq: Vector2.DistanceSquared(v.Car.Transform.Position, observer)))
                .Where(item => item.DistSq <= 55f * 55f)
                .OrderBy(item => item.DistSq)
                .Take(8);
            foreach (var (vehicle, distSq) in nearby)
            {
                var vCar = vehicle.Car;
                var vForward = vCar.Transform.Rotation;
                if (vForward.LengthSquared() <= 1e-6f) continue;
                vForward = Vector2.Normalize(vForward);
                var vPos = vCar.Transform.Position;
                var vFront = vPos + vForward * (vCar.Settings.Length * 0.48f);
                lights.Add(Light.Spot(
                    new(vFront, 0.28f),
                    new(vForward.X, vForward.Y, -0.08f),
                    new(1.0f, 0.94f, 0.80f),
                    2.05f,
                    20f,
                    15f,
                    34f,
                    castShadows: false,
                    falloffRadius: 2.4f));
                if (distSq <= 22f * 22f)
                {
                    var vRear = vPos - vForward * (vCar.Settings.Length * 0.52f);
                    var vBrake = Math.Clamp(vCar.Controller.Braking, 0f, 1f);
                    lights.Add(Light.Spot(
                        new(vRear, 0.26f),
                        new(-vForward.X, -vForward.Y, -0.25f),
                        new(1.0f, 0.14f, 0.08f),
                        float.Lerp(0.65f, 1.6f, vBrake),
                        float.Lerp(3.5f, 5.5f, vBrake),
                        38f,
                        72f,
                        castShadows: false,
                        falloffRadius: 0.85f));
                }
            }
        }

        // Flashing hazard beacons atop highway barricades.
        foreach (var (section, beaconPos) in Map.BarricadeBeacons)
        {
            if (Vector2.DistanceSquared(new(beaconPos.X, beaconPos.Y), observer) > 60f * 60f) continue;
            var phase = (_sceneClockSeconds * 2.1 + section * 0.37) % 1.0;
            if (phase < 0) phase += 1.0;
            var pulse = phase < 0.20 ? 1.0f : phase < 0.34 ? 0.15f : phase < 0.50 ? 0.85f : 0.12f;
            lights.Add(Light.Point(
                beaconPos,
                new(1.0f, 0.34f, 0.05f),
                2.4f * pulse,
                11f,
                castShadows: true,
                falloffRadius: 1.2f));
        }

        return lights.ToArray();
    }

    RenderFrame IScene.CaptureFrame() => CaptureFrame();

    public void Dispose()
    {
        _disposed = true;
        Traffic?.Dispose();
        Player.Dispose();
    }
}
