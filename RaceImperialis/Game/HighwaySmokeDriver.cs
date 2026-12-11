using System.Numerics;
using WolfSlop.Engine.Input;

namespace RaceImperialis.Game;

/// <summary>Drives the real car through the generated highway in automated checks.</summary>
internal sealed class HighwaySmokeDriver(IKeyboardInput? keyboard = null, bool takeRamps = false) : IKeyboardInput, ISteeringInput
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
        var nearRamp = takeRamps && (highway.RampAt(pose.Position.Y + 26) != null ||
            highway.RampAt(pose.Position.Y - 12) != null);
        var targetY = pose.Position.Y + (nearRamp ? 3 + car.Controller.Speed * .16f : 5 + car.Controller.Speed * .23f);
        var road = highway.RoadAt(targetY);
        var section = highway.FirstSection + (long)MathF.Floor(targetY / GeneratedHighway.SectionLength);
        var bypass = 0f;
        for (var index = section - 1; index <= section + 1; index++)
        {
            if (highway.ObstacleAt(index) is not { } obstacle) continue;
            var obstacleY = (index - highway.FirstSection) * GeneratedHighway.SectionLength + obstacle.Row + 1f;
            var distance = MathF.Abs(obstacleY - targetY);
            var phase = Math.Clamp((BypassDistance - distance) / (BypassDistance - BypassHoldDistance), 0, 1);
            var blend = phase * phase * phase * (10 + phase * (-15 + 6 * phase));
            var obstacleRoad = highway.RoadAt(obstacleY);
            var blockedX = MathF.Floor(obstacleRoad.LaneCenter(obstacle.Lane));
            var clearance = car.Settings.Width / 2 + .1f;
            if (obstacleRoad.Center < blockedX - clearance || obstacleRoad.Center > blockedX + 1 + clearance)
                continue;

            var openLane = obstacle.Lane < GeneratedHighway.FirstLane + obstacleRoad.LaneCount - 1
                ? obstacle.Lane + 1 : obstacle.Lane - 1;
            var shift = (obstacleRoad.LaneCenter(openLane) - obstacleRoad.Center) * blend;
            if (MathF.Abs(shift) > MathF.Abs(bypass)) bypass = shift;
        }

        var room = MathF.Max(0, road.HalfWidth - car.Settings.Width / 2);
        var offset = Math.Clamp(bypass, -room, room);
        var delta = new Vector2(DrivingCenter(targetY) + offset, targetY) - pose.Position;
        var cross = pose.Direction.X * delta.Y - pose.Direction.Y * delta.X;
        var turn = MathF.Atan2(2 * car.Settings.Wheelbase * cross, delta.LengthSquared());
        Steering = Math.Clamp(turn / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1);
        var speedLimit = nearRamp ? 12f : TargetSpeed;
        var asphalt = car.Settings.Asphalt;
        // Allow enough braking distance to enter the tightest part of each turn with grip in reserve.
        for (var ahead = 0; ahead <= 27; ahead += 3)
        {
            var y = pose.Position.Y + ahead;
            var before = DrivingCenter(y - .5f);
            var center = DrivingCenter(y);
            var after = DrivingCenter(y + .5f);
            var slope = after - before;
            var curvature = 4 * MathF.Abs(after + before - 2 * center) / MathF.Pow(1 + slope * slope, 1.5f);
            var cornerSpeedSquared = asphalt.MaxLateralAcceleration * .72f / MathF.Max(curvature, .001f);
            speedLimit = MathF.Min(speedLimit, MathF.Sqrt(cornerSpeedSquared + 1.6f * asphalt.BrakeDeceleration * ahead));
        }
        if (scene.Traffic is { } traffic)
        {
            foreach (var vehicle in traffic.Vehicles)
            {
                if (vehicle.Driver.DirectionSign < 0) continue;
                var position = vehicle.Car.Transform.Position;
                var gap = position.Y - pose.Position.Y;
                if (gap <= 0 || gap > 40) continue;
                var laneCenter = highway.RoadAt(position.Y).Center + offset;
                if (MathF.Abs(position.X - laneCenter) > (car.Settings.Width + vehicle.Car.Settings.Width) / 2 + .15f) continue;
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

        float DrivingCenter(float y)
        {
            var main = highway.RoadAt(y).Center;
            if (!takeRamps) return main;
            if (highway.RampAt(y) is { } ramp) return ramp.Center;
            var row = y - MathF.Floor(y / GeneratedHighway.SectionLength) * GeneratedHighway.SectionLength;
            var start = y - row;
            const float approach = 28;
            const float mergeDistance = 14;
            if (row < mergeDistance && highway.RampAt(start - .01f) is { } merge)
                return float.Lerp(main, merge.Center, Blend(1 - row / mergeDistance));
            var toNextSection = GeneratedHighway.SectionLength - row;
            if (toNextSection < approach && highway.RampAt(start + GeneratedHighway.SectionLength) is { } exit)
                return float.Lerp(main, exit.Center, Blend(1 - toNextSection / approach));
            return main;
        }

        static float Blend(float t) => t * t * t * (10 + t * (-15 + 6 * t));
    }
}
