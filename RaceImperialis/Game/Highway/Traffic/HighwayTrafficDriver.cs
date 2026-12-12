using System.Numerics;
using WolfSlop.Engine.Input;

namespace RaceImperialis.Game;

internal enum PlayerWarning { None, Horn, Collision, Imminent, HeadOn, ImminentHeadOn }

internal readonly record struct HighwayTrafficLane(bool CanEnter, bool ObstacleAhead, float SpeedLimit,
    PlayerWarning Warning = PlayerWarning.None, int EscapeSide = 0);

internal sealed class HighwayTrafficDriver(int lane, float cruiseSpeed, Random random, int directionSign, bool usesRamp) : IKeyboardInput, ISteeringInput, IMouseInput
{
    internal const float MergeDuration = 2.2f;
    private const float HeadOnMergeDuration = .85f;
    private const float PanicDuration = 1.45f;
    private const float SteeringLead = .35f;
    private float _mergeTime;
    private float _mergeDuration = MergeDuration;
    private float _laneChangeIn = 4 + 6 * random.NextSingle();
    private float _slowdownIn = 5 + 7 * random.NextSingle();
    private float _slowdownRemaining;
    private float _slowdownSpeed;
    private float _panicRemaining;
    private int _panicSide;

    public int DirectionSign { get; } = directionSign;
    public bool UsesRamp { get; private set; } = usesRamp;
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

    public void Update(GeneratedHighway road, CarObject car, ReadOnlySpan<HighwayTrafficLane> lanes, float seconds, bool playerPassing = false)
    {
        if (_panicRemaining > 0)
        {
            _panicRemaining = playerPassing ? 0 : _panicRemaining - seconds;
            if (_panicRemaining > 0)
            {
                SteerInPanic(road, car);
                return;
            }

            // Resume from the lane the car actually reached, including after an impact.
            var position = car.Transform.Position;
            if (RampAt(road, position.Y) is { } ramp)
            {
                var onRamp = MathF.Abs(position.X - ramp.Center) <= ramp.HalfWidth;
                var mainRoad = road.TrafficRoadAt(position.Y, DirectionSign, usesRamp: false);
                var onMainRoad = MathF.Abs(position.X - mainRoad.Center) <= mainRoad.HalfWidth;
                if (onRamp != onMainRoad) UsesRamp = onRamp;
            }
            Lane = TargetLane = LaneAt(road, position);
            _mergeDuration = MergeDuration;
            _mergeTime = 0;
            _laneChangeIn = 2;
        }

        if (Lane != TargetLane || _mergeDuration == HeadOnMergeDuration)
        {
            _mergeTime += seconds;
            if (_mergeTime >= _mergeDuration) Lane = TargetLane;
            if (_mergeTime >= HeadOnMergeDuration + .45f && _mergeDuration == HeadOnMergeDuration)
                _mergeDuration = MergeDuration;
        }

        var laneIndex = Lane - GeneratedHighway.FirstLane;
        var current = lanes[laneIndex];
        var targetWarning = lanes[TargetLane - GeneratedHighway.FirstLane].Warning;
        _laneChangeIn = playerPassing ? MathF.Max(_laneChangeIn, 1.2f) : _laneChangeIn - seconds;
        if (Lane != TargetLane)
        {
            if (targetWarning >= PlayerWarning.Collision && Available(current))
            {
                // Reverse the merge from the same interpolated position when the player cuts into its destination.
                (Lane, TargetLane) = (TargetLane, Lane);
                _mergeTime = MathF.Max(0, _mergeDuration - _mergeTime - 2 * SteeringLead);
                current = lanes[Lane - GeneratedHighway.FirstLane];
            }
            else if (targetWarning >= PlayerWarning.Collision)
            {
                var actualLane = LaneAt(road, car.Transform.Position);
                var escapeLane = AdjacentLane(lanes, actualLane, lanes[TargetLane - GeneratedHighway.FirstLane]);
                if (escapeLane != actualLane)
                {
                    Lane = actualLane;
                    StartMerge(escapeLane, targetWarning);
                    current = lanes[Lane - GeneratedHighway.FirstLane];
                }
            }
            if (_mergeDuration > HeadOnMergeDuration && current.Warning >= PlayerWarning.HeadOn)
            {
                _mergeTime = MathF.Max(0, (_mergeTime + SteeringLead) * HeadOnMergeDuration / _mergeDuration - SteeringLead);
                _mergeDuration = HeadOnMergeDuration;
            }
        }
        else if (current.Warning != PlayerWarning.None || current.ObstacleAhead || _laneChangeIn <= 0)
        {
            var escapeLane = AdjacentLane(lanes, Lane, current);
            if (escapeLane != Lane) StartMerge(escapeLane, current.Warning);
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
        if (destination.Warning == PlayerWarning.ImminentHeadOn)
        {
            // A safe merge was unavailable. Commit to a direction even if a car or wall is in the way.
            _panicRemaining = PanicDuration;
            _panicSide = destination.EscapeSide == 0 ? DirectionSign : destination.EscapeSide;
            Lane = TargetLane;
            if (Threatened(lanes, Lane + _panicSide) && !Threatened(lanes, Lane - _panicSide))
                _panicSide = -_panicSide;
            var escapeLane = Lane + _panicSide;
            var roadUnderCar = road.TrafficRoadAt(car.Transform.Position.Y, DirectionSign, UsesRamp);
            if (!UsesRamp && escapeLane is >= GeneratedHighway.FirstLane and <= GeneratedHighway.LastLane &&
                roadUnderCar.WidthOfLane(escapeLane) >= car.Settings.Width)
                TargetLane = escapeLane;
            SteerInPanic(road, car);
            return;
        }
        var limit = MathF.Min(CruiseSpeed, MathF.Min(current.SpeedLimit, destination.SpeedLimit));
        if (Lane == TargetLane && current.ObstacleAhead) limit = MathF.Min(limit, CruiseSpeed * .65f);
        limit = destination.Warning switch
        {
            PlayerWarning.HeadOn => MathF.Min(limit, CruiseSpeed * .38f),
            PlayerWarning.Imminent => 0,
            PlayerWarning.Collision => MathF.Min(limit, CruiseSpeed * .60f),
            PlayerWarning.Horn => MathF.Min(limit, CruiseSpeed * .72f),
            _ => limit
        };
        if (_slowdownRemaining > 0) limit = MathF.Min(limit, _slowdownSpeed);
        var speed = car.Controller.Speed;
        KeyState = new() { Forward = speed < limit - .1f, Jump = speed > limit + .2f };

        // Target a point slightly ahead in the merge to account for the car's steering response.
        var phase = Math.Clamp((_mergeTime + SteeringLead) / _mergeDuration, 0, 1);
        var blend = phase * phase * (3 - 2 * phase);
        var pose = car.Transform;
        var urgentSteering = _mergeDuration == HeadOnMergeDuration || destination.Warning >= PlayerWarning.HeadOn;
        var lookahead = urgentSteering ? 1.5f + speed * .15f : 3.2f + speed * .21f;
        var targetY = pose.Position.Y + DirectionSign * lookahead;
        var targetRoad = road.TrafficRoadAt(targetY, DirectionSign, UsesRamp);
        var targetX = float.Lerp(targetRoad.LaneCenter(Lane), targetRoad.LaneCenter(TargetLane), blend);
        if (destination.Warning is PlayerWarning.Horn or PlayerWarning.Imminent or PlayerWarning.HeadOn)
        {
            var inLaneRoom = MathF.Max(0, (targetRoad.WidthOfLane(TargetLane) - car.Settings.Width) * .5f - .08f);
            targetX += destination.EscapeSide * inLaneRoom;
        }
        var target = new Vector2(MathF.Min(targetX, targetRoad.Center + targetRoad.HalfWidth - car.Settings.Width / 2 - .1f), targetY);
        SteerToward(car, target);
    }

    private int LaneAt(GeneratedHighway road, Vector2 position)
    {
        var section = road.TrafficRoadAt(position.Y, DirectionSign, UsesRamp);
        var laneIndex = (int)MathF.Floor((position.X - section.LeftEdge) / section.LaneSpacing);
        var lastIndex = UsesRamp ? 0 : Math.Clamp(section.LaneCount - 1, 0, GeneratedHighway.MaxLanes - 1);
        return GeneratedHighway.FirstLane + Math.Clamp(laneIndex, 0, lastIndex);
    }

    private int AdjacentLane(ReadOnlySpan<HighwayTrafficLane> lanes, int from, HighwayTrafficLane threat)
    {
        var index = from - GeneratedHighway.FirstLane;
        var left = index > 0 && Available(lanes[index - 1]);
        var right = index + 1 < lanes.Length && Available(lanes[index + 1]);
        if (!left) return right ? from + 1 : from;
        if (!right) return from - 1;
        var preferLeft = threat.Warning == PlayerWarning.None ? random.Next(2) == 0 :
            (threat.EscapeSide == 0 ? DirectionSign : threat.EscapeSide) < 0;
        return preferLeft ? from - 1 : from + 1;
    }

    private void StartMerge(int destination, PlayerWarning warning)
    {
        TargetLane = destination;
        _mergeTime = 0;
        _mergeDuration = warning switch
        {
            PlayerWarning.HeadOn or PlayerWarning.ImminentHeadOn => HeadOnMergeDuration,
            PlayerWarning.Collision or PlayerWarning.Imminent => 1.35f,
            PlayerWarning.Horn => 1.2f,
            _ => MergeDuration
        };
        _laneChangeIn = 5 + 8 * random.NextSingle();
    }

    private static bool Threatened(ReadOnlySpan<HighwayTrafficLane> lanes, int lane) =>
        lane is >= GeneratedHighway.FirstLane and <= GeneratedHighway.LastLane &&
        lanes[lane - GeneratedHighway.FirstLane].Warning >= PlayerWarning.Collision;

    private void SteerInPanic(GeneratedHighway road, CarObject car)
    {
        var speed = car.Controller.Speed;
        var targetY = car.Transform.Position.Y + DirectionSign * (1.1f + speed * .10f);
        var targetRoad = road.TrafficRoadAt(targetY, DirectionSign, UsesRamp);
        var targetX = targetRoad.LaneCenter(TargetLane);
        if (TargetLane == Lane)
        {
            targetX = targetRoad.Center + _panicSide * (targetRoad.HalfWidth + targetRoad.LaneSpacing * 1.5f);
            if (!UsesRamp && RampAt(road, targetY) is { } ramp)
            {
                var rampOffset = (ramp.Center - targetRoad.Center) * _panicSide - targetRoad.HalfWidth;
                if (rampOffset > 0 && rampOffset - ramp.HalfWidth < targetRoad.LaneSpacing * 1.5f)
                    targetX = ramp.Center;
            }
        }
        KeyState = new() { Forward = speed < MathF.Min(CruiseSpeed + 2.5f, car.Settings.Asphalt.MaxForwardSpeed) };
        SteerToward(car, new(targetX, targetY));
    }

    private GeneratedHighway.RoadCrossSection? RampAt(GeneratedHighway road, float y) =>
        DirectionSign > 0 ? road.RampAt(y) : road.OpposingRampAt(y);

    private void SteerToward(CarObject car, Vector2 target)
    {
        var pose = car.Transform;
        var offset = target - pose.Position;
        var cross = pose.Rotation.X * offset.Y - pose.Rotation.Y * offset.X;
        var turn = MathF.Atan2(2 * car.Settings.Wheelbase * cross, offset.LengthSquared());
        Steering = Math.Clamp(turn / (car.Settings.MaxSteeringDegrees * MathF.PI / 180), -1, 1);
    }

    private static bool Available(HighwayTrafficLane lane) => lane.CanEnter && !lane.ObstacleAhead && lane.Warning == PlayerWarning.None;
}
