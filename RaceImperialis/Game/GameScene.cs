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
    private readonly IKeyboardInput _input;
    private bool _disposed;
    private float _aspectRatio;
    private readonly CarSfxState[] _audioCars = new CarSfxState[1];
    private readonly List<SfxImpact> _audioImpacts = [];
    private double _drivingSeconds;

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
        var maxFrameTime = Traffic != null ? HighwayTraffic.MaxFrameMilliseconds : MaxSoloFrameMilliseconds;
        var milliseconds = float.IsFinite(deltaMilliseconds) ? Math.Clamp(deltaMilliseconds, 0, maxFrameTime) : 0;
        _drivingSeconds += milliseconds / 1000.0;
        var pose = Player.Transform;
        var position = pose.Position;
        if (Map.TryAdvance(ref position))
        {
            Player.Transform = pose with { Position = position };
            Traffic?.Translate(position.Y - pose.Position.Y);
        }
        if (Traffic != null)
            Traffic.Update(Player, milliseconds, _audioImpacts);
        else
            Player.Update(milliseconds);
        if (Map.UpdateDayCycle(_drivingSeconds, Player.Controller.Velocity.Y))
        {
            var view = Player.Look.View(Player.Transform, Player.Camera.ThirdPerson, Map.RendererMap, Player.Settings);
            Map.TryCompleteDayTransition(_drivingSeconds, Player.Transform.Position, view.Position);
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
            DynamicLights = HighwayDynamicLighting.Capture(Map, car, Traffic, carView.Position, _drivingSeconds),
            FirstPerson = camera.ThirdPerson ? default : new(FirstPersonViewKind.Cockpit,
                -Math.Clamp(car.Controller.SteeringAngle / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1)
                    * car.Settings.SteeringWheelDegrees * MathF.PI / 180)
        };
    }

    RenderFrame IScene.CaptureFrame() => CaptureFrame();

    public void Dispose()
    {
        _disposed = true;
        Traffic?.Dispose();
        Player.Dispose();
    }
}
