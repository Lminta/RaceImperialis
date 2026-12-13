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
    internal const int TicksPerSecond = 120;
    internal const float StepMilliseconds = 1000f / TicksPerSecond;
    private const float MaxSoloFrameMilliseconds = 250;
    private const double HornCooldownSeconds = .36;
    private const double HornWarningSeconds = 2.1;
    private const double HighBeamFlashSeconds = .28;
    private readonly DrivingInput _input;
    private readonly IMouseInput _mouse;
    private readonly GameplaySettings _gameplay;
    private double _accumulator;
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
    internal RunSession? Run { get; private set; }
    internal VehicleDamageStage PlayerDamage => Run?.Durability.Stage ?? VehicleDamageStage.Good;
    internal double DrivingSeconds => _drivingSeconds;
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
        _input = new(input);
        _mouse = mouse;
        _gameplay = gameplay;
        var start = map.Spawn;
        var direction = Vector2.Normalize(new(start.DirectionX, start.DirectionY));
        Player = new CarObject(_input, mouse, map.NavigationMap, gameplay.Car, gameplay.CameraShake)
        {
            Transform = new Transform { Position = new(start.X, start.Y), Rotation = direction }
        };
        ApplyGraphicsSettings(settings);
        if (enableHighwayTraffic && character is HighwayCarAppearance && gameplay.Traffic.VehiclesPerDirection > 0)
            Traffic = new(map, gameplay.Traffic, gameplay.Car, Player.Transform.Position);
        Player.Controller.WorldImpact += impact =>
        {
            Run?.Impact(null, impact.Speed);
            if (_audioImpacts.Count < 64)
                _audioImpacts.Add(new(0, impact.Position, Map.GetImpactMaterial(impact.CellX, impact.CellY), impact.Speed));
        };
    }

    internal RunSession BeginRun()
    {
        if (Run != null || _drivingSeconds != 0) throw new InvalidOperationException("A run needs a fresh scene.");
        Run = new(_gameplay, Map.Seed, Map.DistanceAt(Player.Transform.Position) * CarSettings.MetersPerBlock);
        _input.Durability = Run.Durability;
        return Run;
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
        var cars = PlayerDamage == VehicleDamageStage.Wrecked ? Array.Empty<CarSfxState>() : _audioCars;
        return new(frame.Position, frame.Direction, cars, _audioImpacts, active, seconds)
        {
            HornPosition = _hornPressed ? Player.Transform.Position : null
        };
    }

    public void SetPaused(bool paused)
    {
        if (Paused == paused) return;
        Paused = paused;
        _accumulator = 0;
        Player.Controller.ResetTiming();
        Traffic?.ResetTiming();
    }

    public void Update(float deltaMilliseconds)
    {
        _audioImpacts.Clear();
        _hornPressed = false;
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (Paused || Run?.Result != null) return;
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
        if (Traffic == null && Run == null)
            Player.Update(milliseconds);
        else
        {
            // Step scoring and contacts together, including when the traffic cap is zero.
            _accumulator += milliseconds;
            while (_accumulator + .0001 >= StepMilliseconds)
            {
                _accumulator = Math.Max(0, _accumulator - StepMilliseconds);
                if (Traffic != null)
                    Traffic.Step(Player, _audioImpacts, _drivingSeconds - _hornStartedAt < HornWarningSeconds, Run);
                else
                    Player.Update(StepMilliseconds);
                Run?.Tick(Map.DistanceAt(Player.Transform.Position) * CarSettings.MetersPerBlock);
                if (Run?.Result != null)
                {
                    if (PlayerDamage == VehicleDamageStage.Wrecked)
                        Player.Controller.ResolveCarContact(Player.Transform.Position, Vector2.Zero);
                    break;
                }
            }
        }
        var controller = Player.Controller;
        // Positive yaw turns left in world coordinates. Positive screen rotation pushes the pendant left.
        var rightwardAcceleration = -controller.SignedSpeed * controller.AngularVelocity;
        _pendant.Update(rightwardAcceleration, milliseconds / 1000);
        var districtDue = Map.UpdateDistrict(Player.Transform.Position.Y);
        if ((Run == null && Map.UpdateDayCycle(_drivingSeconds, Player.Controller.Velocity.Y)) || districtDue)
        {
            var view = CaptureCameraView(Map.RendererMap);
            Map.TryCompleteSkyTransitions(_drivingSeconds, Player.Transform.Position, view.Position);
        }
    }

    internal void UpdateWreckCamera(float seconds)
    {
        var switched = _input.ConsumeViewToggle();
        if (switched) Player.Camera.ThirdPerson = !Player.Camera.ThirdPerson;
        var movement = _mouse.ConsumeMovement();
        if (Player.Camera.ThirdPerson) Player.Look.Update(seconds, movement, Player.Settings);
        else if (switched) Player.Look.Reset();
        Player.Look.UpdateShake(seconds, 0, 0);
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
        var damage = PlayerDamage;
        var runningLights = Map.VehicleRunningLightsOn;
        var highBeam = _drivingSeconds - _hornStartedAt < HighBeamFlashSeconds;
        var vehicleLamps = new List<Sprite>();
        Sprite? sprite = null;
        if (camera.ThirdPerson && carView.Distance > .35f)
        {
            Sprite? lamps = null;
            sprite = highwayAppearance?.CreatePlayerSprite(car, carView, runningLights, highBeam, damage, out lamps)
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
            Hood = camera.ThirdPerson ? null : highwayAppearance?.CreatePlayerHood(car, damage),
            RaisedHood = !camera.ThirdPerson && damage == VehicleDamageStage.Wrecked
                ? highwayAppearance?.CreateRaisedHood(car, carView, plane.Length(), _aspectRatio) : null,
            Traffic = trafficSprites,
            RoadsideSprites = roadsideSprites,
            VehicleLamps = vehicleLamps,
            DynamicLights = HighwayDynamicLighting.Capture(Map, car, Traffic, carView.Position, _drivingSeconds,
                highBeam, damage == VehicleDamageStage.Wrecked),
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
