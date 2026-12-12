using System.Numerics;
using WolfSlop.Engine.Input;

namespace RaceImperialis.Game;

internal readonly record struct HighwayTrafficLane(bool CanEnter, bool ObstacleAhead, float SpeedLimit);

internal sealed class HighwayTrafficDriver(int lane, float cruiseSpeed, Random random, int directionSign, bool usesRamp) : IKeyboardInput, ISteeringInput, IMouseInput
{
    internal const float MergeDuration = 2.2f;
    private float _mergeTime;
    private float _laneChangeIn = 4 + 6 * random.NextSingle();
    private float _slowdownIn = 5 + 7 * random.NextSingle();
    private float _slowdownRemaining;
    private float _slowdownSpeed;

    public int DirectionSign { get; } = directionSign;
    public bool UsesRamp { get; } = usesRamp;
    public int Lane { get; private set; } = lane;
    public int TargetLane { get; private set; } = lane;
    public float CruiseSpeed { get; } = cruiseSpeed;
    public KeyState KeyState { get; private set; }
    public float Steering { get; private set; }
    public bool Braking => KeyState.Jump;

    public bool ConsumeJump() => false;
    public bool ConsumeViewToggle() => false;
    public bool ConsumeAction() => false;
    public Vector2 ConsumeMovement() => Vector2.Zero;

    public void Update(GeneratedHighway road, CarObject car, ReadOnlySpan<HighwayTrafficLane> lanes, float seconds)
    {
        if (Lane != TargetLane)
        {
            _mergeTime += seconds;
            if (_mergeTime >= MergeDuration) Lane = TargetLane;
        }

        var laneIndex = Lane - GeneratedHighway.FirstLane;
        var current = lanes[laneIndex];
        _laneChangeIn -= seconds;
        if (Lane == TargetLane && (current.ObstacleAhead || _laneChangeIn <= 0))
        {
            var left = laneIndex > 0 && Available(lanes[laneIndex - 1]);
            var right = laneIndex + 1 < lanes.Length && Available(lanes[laneIndex + 1]);
            if (left || right)
            {
                TargetLane = Lane + (left && (!right || random.Next(2) == 0) ? -1 : 1);
                _mergeTime = 0;
                _laneChangeIn = 5 + 8 * random.NextSingle();
            }
            else if (_laneChangeIn <= 0) _laneChangeIn = 1;
        }

        _slowdownIn -= seconds;
        _slowdownRemaining = MathF.Max(0, _slowdownRemaining - seconds);
        if (_slowdownIn <= 0)
        {
            _slowdownIn = 7 + 10 * random.NextSingle();
            _slowdownRemaining = 1 + random.NextSingle();
            _slowdownSpeed = CruiseSpeed * (.64f + .16f * random.NextSingle());
        }

        var destination = lanes[TargetLane - GeneratedHighway.FirstLane];
        var limit = MathF.Min(CruiseSpeed, MathF.Min(current.SpeedLimit, destination.SpeedLimit));
        if (Lane == TargetLane && current.ObstacleAhead) limit = MathF.Min(limit, CruiseSpeed * .65f);
        if (_slowdownRemaining > 0) limit = MathF.Min(limit, _slowdownSpeed);
        var speed = car.Controller.Speed;
        KeyState = new() { Forward = speed < limit - .1f, Jump = speed > limit + .2f };

        // Target a point slightly ahead in the merge to account for the car's steering response.
        var phase = Math.Clamp((_mergeTime + .35f) / MergeDuration, 0, 1);
        var blend = phase * phase * (3 - 2 * phase);
        var pose = car.Transform;
        var targetY = pose.Position.Y + DirectionSign * (3.2f + speed * .21f);
        var targetRoad = road.TrafficRoadAt(targetY, DirectionSign, UsesRamp);
        var targetX = float.Lerp(targetRoad.LaneCenter(Lane), targetRoad.LaneCenter(TargetLane), blend);
        var target = new Vector2(MathF.Min(targetX, targetRoad.Center + targetRoad.HalfWidth - car.Settings.Width / 2 - .1f), targetY);
        var offset = target - pose.Position;
        var cross = pose.Rotation.X * offset.Y - pose.Rotation.Y * offset.X;
        var turn = MathF.Atan2(2 * car.Settings.Wheelbase * cross, offset.LengthSquared());
        Steering = Math.Clamp(turn / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1);
    }

    private static bool Available(HighwayTrafficLane lane) => lane.CanEnter && !lane.ObstacleAhead;
}
