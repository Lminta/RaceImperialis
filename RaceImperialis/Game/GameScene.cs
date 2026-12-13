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
    private const float MaxSoloFrameMilliseconds = 250;
    private const double HornCooldownSeconds = .36;
    private const double HornWarningSeconds = 2.1;
    private const double HighBeamFlashSeconds = .28;
    private readonly IKeyboardInput _input;
    private bool _disposed;
    private float _aspectRatio;
    private readonly CarSfxState[] _audioCars = new CarSfxState[1];
    private readonly List<SfxImpact> _audioImpacts = [];
    private readonly CockpitPendant _pendant = new();
    private double _drivingSeconds;
    private double _hornStartedAt = double.NegativeInfinity;
    private bool _hornPressed;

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
        ApplyGraphicsSettings(settings);
        if (enableHighwayTraffic && character is HighwayCarAppearance && gameplay.Traffic.VehiclesPerDirection > 0)
            Traffic = new(map, gameplay.Traffic, gameplay.Car, Player.Transform.Position);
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
        return new(frame.Position, frame.Direction, _audioCars, _audioImpacts, active, seconds)
        {
            HornPosition = _hornPressed ? Player.Transform.Position : null
        };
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
        _hornPressed = false;
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Paused) return;
        var maxFrameTime = Traffic != null ? HighwayTraffic.MaxFrameMilliseconds : MaxSoloFrameMilliseconds;
        var milliseconds = float.IsFinite(deltaMilliseconds) ? Math.Clamp(deltaMilliseconds, 0, maxFrameTime) : 0;
        _drivingSeconds += milliseconds / 1000.0;
        if (_input.ConsumeAction() && _drivingSeconds - _hornStartedAt >= HornCooldownSeconds)
        {
            _hornStartedAt = _drivingSeconds;
            _hornPressed = true;
        }
        var pose = Player.Transform;
        var position = pose.Position;
        if (Map.TryAdvance(ref position))
        {
            Player.Transform = pose with { Position = position };
            Traffic?.Translate(position.Y - pose.Position.Y);
        }
        if (Traffic != null)
            Traffic.Update(Player, milliseconds, _audioImpacts, _drivingSeconds - _hornStartedAt < HornWarningSeconds);
        else
            Player.Update(milliseconds);
        var controller = Player.Controller;
        // Positive yaw turns left in world coordinates. Positive screen rotation pushes the pendant left.
        var rightwardAcceleration = -controller.SignedSpeed * controller.AngularVelocity;
        _pendant.Update(rightwardAcceleration, milliseconds / 1000);
        var districtDue = Map.UpdateDistrict(Player.Transform.Position.Y);
        if (Map.UpdateDayCycle(_drivingSeconds, Player.Controller.Velocity.Y) || districtDue)
        {
            var view = CaptureCameraView(Map.RendererMap);
            Map.TryCompleteSkyTransitions(_drivingSeconds, Player.Transform.Position, view.Position);
        }
    }

    public ExampleRenderFrame CaptureFrame()
    {
        var camera = Player.Camera;
        var map = Map.RendererMap;
        var car = Player;
        var carView = CaptureCameraView(map);
        var shake = car.Look.Shake;
        var direction = car.Look.Direction(car.Transform);
        var cosine = MathF.Cos(shake.X);
        var sine = MathF.Sin(shake.X);
        direction = new(direction.X * cosine - direction.Y * sine, direction.X * sine + direction.Y * cosine);
        var plane = new Vector2(direction.Y, -direction.X) * camera.Plane.Length();
        var highwayAppearance = Character as HighwayCarAppearance;
        var runningLights = Map.VehicleRunningLightsOn;
        var highBeam = _drivingSeconds - _hornStartedAt < HighBeamFlashSeconds;
        var vehicleLamps = new List<Sprite>();
        Sprite? sprite = null;
        if (camera.ThirdPerson && carView.Distance > .35f)
        {
            Sprite? lamps = null;
            sprite = highwayAppearance?.CreatePlayerSprite(car, carView, runningLights, highBeam, out lamps)
                ?? Character.CreateSprite(car, carView.Position);
            if (lamps is { } playerLamps) vehicleLamps.Add(playerLamps);
        }
        Sprite[] trafficSprites = [];
        if (Traffic != null && highwayAppearance != null)
        {
            trafficSprites = new Sprite[Traffic.Vehicles.Count];
            for (var index = 0; index < trafficSprites.Length; index++)
            {
                trafficSprites[index] = highwayAppearance.CreateTrafficSprite(Traffic.Vehicles[index], carView.Position, runningLights, out var lamps);
                if (lamps is { } trafficLamps) vehicleLamps.Add(trafficLamps);
            }
        }
        var roadsidePeople = Map.CapturePedestrians(_drivingSeconds);
        var roadsideSprites = new List<Sprite>(roadsidePeople.Length + Map.ParkedCars.Count);
        roadsideSprites.AddRange(roadsidePeople);
        if (highwayAppearance != null)
            foreach (var parkedCar in Map.ParkedCars)
                roadsideSprites.Add(highwayAppearance.CreateParkedCarSprite(parkedCar));
        return new(carView.Position, direction, plane, map, car.Look.Pitch + shake.Y, carView.Elevation, sprite)
        {
            AspectRatio = _aspectRatio,
            Lighting = Map.DistrictSkyLighting(carView.Position),
            PlayerShadow = sprite != null ? highwayAppearance?.CreatePlayerShadow(car) : null,
            Hood = camera.ThirdPerson ? null : highwayAppearance?.CreatePlayerHood(car),
            Traffic = trafficSprites,
            RoadsideSprites = roadsideSprites,
            VehicleLamps = vehicleLamps,
            DynamicLights = HighwayDynamicLighting.Capture(Map, car, Traffic, carView.Position, _drivingSeconds, highBeam),
            FirstPerson = camera.ThirdPerson ? default : new(FirstPersonViewKind.Cockpit,
                -Math.Clamp(car.Controller.SteeringAngle / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1)
                    * car.Settings.SteeringWheelDegrees * MathF.PI / 180, _pendant.Angle)
        };
    }

    private CameraView CaptureCameraView(RenderMap map) => !Player.Camera.ThirdPerson && Character is HighwayCarAppearance
        ? HighwayCarAppearance.CockpitView(Player)
        : Player.Look.View(Player.Transform, Player.Camera.ThirdPerson, map, Player.Settings);

    RenderFrame IScene.CaptureFrame() => CaptureFrame();

    public void Dispose()
    {
        _disposed = true;
        Traffic?.Dispose();
        Player.Dispose();
    }
}
