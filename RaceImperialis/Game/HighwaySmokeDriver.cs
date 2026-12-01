using System.Numerics;
using WolfSlop.Engine.Input;

namespace RaceImperialis.Game;

/// <summary>Drives the real car through the generated highway in automated checks.</summary>
internal sealed class HighwaySmokeDriver(IKeyboardInput? keyboard = null) : IKeyboardInput, ISteeringInput
{
    private const float TargetSpeed = 18.5f;
    private const float BypassDistance = 28;
    private const float BypassHoldDistance = 4;

    public KeyState KeyState { get; private set; }
    public float Steering { get; private set; }

    public bool ConsumeJump() => keyboard?.ConsumeJump() ?? false;
    public bool ConsumeViewToggle() => keyboard?.ConsumeViewToggle() ?? false;
    public bool ConsumeAction() => keyboard?.ConsumeAction() ?? false;

    public void Update(GameScene scene)
    {
        var highway = (GeneratedHighway)scene.Map;
        var car = (CarObject)scene.Player;
        var pose = scene.PlayerPose;
        var targetY = pose.Position.Y + 5 + car.Controller.Speed * .23f;
        var road = highway.RoadAt(targetY);
        var section = highway.FirstSection + (long)MathF.Floor(targetY / GeneratedHighway.SectionLength);
        var bypass = 0f;
        for (var index = section - 1; index <= section + 1; index++)
        {
            if (highway.ObstacleAt(index) is not { Lane: 0 } obstacle) continue;
            var obstacleY = (index - highway.FirstSection) * GeneratedHighway.SectionLength + obstacle.Row + 1f;
            var distance = MathF.Abs(obstacleY - targetY);
            var phase = Math.Clamp((BypassDistance - distance) / (BypassDistance - BypassHoldDistance), 0, 1);
            var blend = phase * phase * phase * (10 + phase * (-15 + 6 * phase));
            var divider = MathF.Round(highway.RoadAt(obstacleY).HalfWidth / 3);
            bypass = MathF.Max(bypass, (divider + .65f) * blend);
        }

        var offset = MathF.Min(road.HalfWidth - 1.5f, bypass);
        var delta = new Vector2(road.Center + offset, targetY) - pose.Position;
        var cross = pose.Direction.X * delta.Y - pose.Direction.Y * delta.X;
        var turn = MathF.Atan2(2 * car.Settings.Wheelbase * cross, delta.LengthSquared());
        Steering = Math.Clamp(turn / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1);
        var speedLimit = TargetSpeed;
        var asphalt = car.Settings.Asphalt;
        // Allow enough braking distance to enter the tightest part of each turn with grip in reserve.
        for (var ahead = 0; ahead <= 27; ahead += 3)
        {
            var y = pose.Position.Y + ahead;
            var before = highway.RoadAt(y - .5f).Center;
            var center = highway.RoadAt(y).Center;
            var after = highway.RoadAt(y + .5f).Center;
            var slope = after - before;
            var curvature = 4 * MathF.Abs(after + before - 2 * center) / MathF.Pow(1 + slope * slope, 1.5f);
            var cornerSpeedSquared = asphalt.MaxLateralAcceleration * .72f / MathF.Max(curvature, .001f);
            speedLimit = MathF.Min(speedLimit, MathF.Sqrt(cornerSpeedSquared + 1.6f * asphalt.BrakeDeceleration * ahead));
        }
        if (scene.Traffic is { } traffic)
        {
            foreach (var vehicle in traffic.Vehicles)
            {
                var position = vehicle.Car.Transform.Position;
                var gap = position.Y - pose.Position.Y;
                if (gap <= 0 || gap > 40) continue;
                var laneCenter = highway.RoadAt(position.Y).Center + offset;
                if (MathF.Abs(position.X - laneCenter) > 1.5f) continue;
                var leadSpeed = MathF.Max(0, vehicle.Car.Controller.Velocity.Y);
                var followingLimit = MathF.Max(0, leadSpeed + (gap - 3 - leadSpeed) / .8f);
                speedLimit = MathF.Min(speedLimit, followingLimit);
            }
        }
        KeyState = new()
        {
            Forward = car.Controller.Speed < speedLimit,
            Jump = car.Controller.Speed > speedLimit + .35f
        };
    }
}
