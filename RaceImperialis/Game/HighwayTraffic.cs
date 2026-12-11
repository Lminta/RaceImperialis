using System.Numerics;
using WolfSlop.Engine.Core;
using WolfSlop.Engine.Physics;

namespace RaceImperialis.Game;

internal sealed class HighwayTraffic : IDisposable
{
    internal sealed record Vehicle(int Id, CarObject Car, HighwayTrafficDriver Driver);

    private const int MaxVehiclesPerDirection = 14;
    internal const int MaxVehicles = 2 * MaxVehiclesPerDirection;
    private const float StepMilliseconds = 1000f / 120;
    private const float SpeedConversion = CarSettings.MetersPerBlock * 3.6f;
    private const float SpawnDistance = GeneratedHighway.MaxRenderDistance + 8;
    private const float RetireDistance = SpawnDistance + 9;
    private const float SpawnSpacing = 21;
    private readonly GeneratedHighway _road;
    private readonly CarSettings _settings;
    private readonly OrientedBoxCollider _collider;
    private readonly Random _random;
    private readonly Random _opposingRandom;
    private readonly List<Vehicle> _vehicles = [];
    private double _accumulator;
    private float _spawnCheck;
    private int _nextId;

    public HighwayTraffic(GeneratedHighway road, CarSettings settings, Vector2 playerPosition)
    {
        _road = road;
        _settings = settings;
        _collider = new(road.NavigationMap, settings.Length, settings.Width);
        _random = new(unchecked(road.Seed * 397 ^ 0x4f643a21));
        _opposingRandom = new(unchecked(road.Seed * 397 ^ 0x19a58c7d));
        for (var ahead = 18; ahead <= 122; ahead += 25)
        {
            TrySpawn(playerPosition.Y + ahead + _random.Next(4), playerPosition, 1);
            TrySpawn(playerPosition.Y + ahead + _opposingRandom.Next(4), playerPosition, -1);
        }
    }

    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public static CarSettings CreateCarSettings(CarSettings player)
    {
        var maxSpeed = MathF.Min(96 / SpeedConversion, player.Asphalt.MaxForwardSpeed * .9f);
        return player with
        {
            Length = 4.69f / CarSettings.MetersPerBlock,
            Width = 1.80f / CarSettings.MetersPerBlock,
            Height = 1.42f / CarSettings.MetersPerBlock,
            Wheelbase = 2.74f / CarSettings.MetersPerBlock,
            Asphalt = player.Asphalt with
            {
                MaxForwardSpeed = maxSpeed,
                MaxReverseSpeed = MathF.Min(player.Asphalt.MaxReverseSpeed, maxSpeed * .5f),
                Acceleration = 4, BrakeDeceleration = 7
            }
        };
    }

    public void ResetTiming()
    {
        _accumulator = 0;
        foreach (var vehicle in _vehicles) vehicle.Car.Controller.ResetTiming();
    }

    public void Translate(float offsetY)
    {
        foreach (var vehicle in _vehicles)
        {
            var pose = vehicle.Car.Transform;
            vehicle.Car.Transform = pose with { Position = pose.Position with { Y = pose.Position.Y + offsetY } };
        }
    }

    public void Update(CarObject player, float milliseconds, List<SfxImpact> impacts)
    {
        if (!float.IsFinite(milliseconds) || milliseconds <= 0) return;
        _accumulator += Math.Min(milliseconds, 100);
        while (_accumulator + .0001 >= StepMilliseconds)
        {
            Step(player, impacts);
            _accumulator = Math.Max(0, _accumulator - StepMilliseconds);
        }
    }

    private void Step(CarObject player, List<SfxImpact> impacts)
    {
        const float seconds = StepMilliseconds / 1000;
        var playerPosition = player.Transform.Position;
        _spawnCheck -= seconds;
        if (_spawnCheck <= 0)
        {
            _spawnCheck = .65f;
            if (player.Controller.Velocity.Y < 80 / SpeedConversion)
                TrySpawn(playerPosition.Y - SpawnDistance, playerPosition, 1);
            TrySpawn(playerPosition.Y + SpawnDistance, playerPosition, 1);
            TrySpawn(playerPosition.Y + SpawnDistance, playerPosition, -1);
            if (player.Controller.Velocity.Y * -1 > 80 / SpeedConversion)
                TrySpawn(playerPosition.Y - SpawnDistance, playerPosition, -1);
        }

        Span<HighwayTrafficLane> lanes = stackalloc HighwayTrafficLane[GeneratedHighway.MaxLanes];
        foreach (var vehicle in _vehicles)
        {
            ObserveLanes(vehicle, player, lanes);
            vehicle.Driver.Update(_road, vehicle.Car, lanes, seconds);
        }
        player.Update(StepMilliseconds);
        foreach (var vehicle in _vehicles) vehicle.Car.Update(StepMilliseconds);

        for (var i = 0; i < _vehicles.Count; i++)
        {
            var vehicle = _vehicles[i];
            if (CarContact.Resolve(player, vehicle.Car, _road.NavigationMap, seconds, firstStopped: false, secondStopped: false) is { } hit)
            {
                player.Look.TriggerImpact(hit.Speed);
                if (impacts.Count < 64) impacts.Add(new(unchecked(1000 + vehicle.Id), hit.Position, "car", hit.Speed));
            }
            for (var j = i + 1; j < _vehicles.Count; j++)
                CarContact.Resolve(vehicle.Car, _vehicles[j].Car, _road.NavigationMap, seconds, firstStopped: false, secondStopped: false);
        }

        for (var i = _vehicles.Count - 1; i >= 0; i--)
        {
            var y = _vehicles[i].Car.Transform.Position.Y;
            if (y >= 3 && y <= GeneratedHighway.WindowLength - 3 &&
                MathF.Abs(y - player.Transform.Position.Y) <= RetireDistance) continue;
            _vehicles[i].Car.Dispose();
            _vehicles.RemoveAt(i);
        }
    }

    private void ObserveLanes(Vehicle vehicle, CarObject player, Span<HighwayTrafficLane> lanes)
    {
        var position = vehicle.Car.Transform.Position;
        var playerPosition = player.Transform.Position;
        var direction = vehicle.Driver.DirectionSign;
        var usesRamp = vehicle.Driver.UsesRamp;
        var playerRoad = _road.TrafficRoadAt(playerPosition.Y, direction, usesRamp);
        var playerLaneCoverage = (playerRoad.LaneSpacing + player.Settings.Width) * .5f + .10f;
        var vehicleSpeed = MathF.Max(0, direction * vehicle.Car.Controller.Velocity.Y);
        var laneEndLookahead = MathF.Max(29, vehicleSpeed * (HighwayTrafficDriver.MergeDuration + .6f));
        var currentRoad = _road.TrafficRoadAt(position.Y, direction, usesRamp);
        var aheadRoad = _road.TrafficRoadAt(position.Y + direction * laneEndLookahead, direction, usesRamp);
        for (var lane = GeneratedHighway.FirstLane; lane <= GeneratedHighway.LastLane; lane++)
        {
            var laneContinues = (!usesRamp || lane == GeneratedHighway.FirstLane) &&
                currentRoad.WidthOfLane(lane) >= GeneratedHighway.MinimumMergeLaneWidth &&
                aheadRoad.WidthOfLane(lane) >= GeneratedHighway.MinimumMergeLaneWidth;
            var observation = new HighwayTrafficLane(laneContinues, false, float.PositiveInfinity);
            var obstacleDistance = direction > 0 ? ObstacleDistance(position.Y, lane) : float.PositiveInfinity;
            if (!laneContinues && (vehicle.Driver.Lane == lane || vehicle.Driver.TargetLane == lane))
            {
                // Treat a closing lane like an obstruction so traffic can merge or brake for a gap.
                var distanceToTaper = 0f;
                while (distanceToTaper < laneEndLookahead &&
                    _road.TrafficRoadAt(position.Y + direction * distanceToTaper, direction, usesRamp)
                        .WidthOfLane(lane) >= _settings.Width + .15f)
                    distanceToTaper += 2;
                obstacleDistance = MathF.Min(obstacleDistance, distanceToTaper);
                observation = observation with { ObstacleAhead = true };
            }
            if (obstacleDistance <= 29)
            {
                var limit = MathF.Sqrt(7 * MathF.Max(0, obstacleDistance - 2.8f));
                observation = new(laneContinues && obstacleDistance > 23, true, limit);
            }

            if (playerRoad.WidthOfLane(lane) >= GeneratedHighway.MinimumMergeLaneWidth &&
                MathF.Abs(playerPosition.X - playerRoad.LaneCenter(lane)) < playerLaneCoverage)
            {
                var gap = direction * (playerPosition.Y - position.Y);
                var playerSpeed = direction * player.Controller.Velocity.Y;
                observation = ObserveVehicle(observation, gap, playerSpeed, vehicleSpeed);
                if (playerSpeed < -1 && gap is > 0 and < 25)
                    observation = observation with { ObstacleAhead = true };
            }
            foreach (var other in _vehicles)
            {
                if (other.Id == vehicle.Id || other.Driver.DirectionSign != direction ||
                    other.Driver.Lane != lane && other.Driver.TargetLane != lane) continue;
                var otherPosition = other.Car.Transform.Position;
                if (other.Driver.UsesRamp != usesRamp &&
                    MathF.Abs(otherPosition.X - _road.TrafficRoadAt(otherPosition.Y, direction, usesRamp).LaneCenter(lane)) >
                    _settings.Width + .25f) continue;
                observation = ObserveVehicle(observation, direction * (otherPosition.Y - position.Y),
                    direction * other.Car.Controller.Velocity.Y, vehicleSpeed);
            }
            lanes[lane - GeneratedHighway.FirstLane] = observation;
        }
    }

    private static HighwayTrafficLane ObserveVehicle(HighwayTrafficLane lane, float gap, float otherSpeed, float vehicleSpeed)
    {
        var speed = MathF.Max(0, otherSpeed);
        // Reserve time to complete the merge, including when the player is closing quickly from behind.
        var rearClearance = 9 + MathF.Max(0, speed - vehicleSpeed) * HighwayTrafficDriver.MergeDuration;
        var canEnter = lane.CanEnter && (gap < -rearClearance || gap > 16);
        var speedLimit = gap < -.25f
            ? lane.SpeedLimit
            : MathF.Min(lane.SpeedLimit, MathF.Max(0, speed + (gap - 3 - speed) / 1.2f));
        return lane with { CanEnter = canEnter, SpeedLimit = speedLimit };
    }

    private float ObstacleDistance(float y, int lane)
    {
        var localSection = (long)MathF.Floor(y / GeneratedHighway.SectionLength);
        for (var offset = 0; offset <= 1; offset++)
        {
            if (_road.ObstacleAt(_road.FirstSection + localSection + offset) is not { } obstacle ||
                obstacle.Lane != lane) continue;
            var gap = (localSection + offset) * GeneratedHighway.SectionLength + obstacle.Row - y;
            if (gap >= -2.25f) return MathF.Max(0, gap);
        }
        return float.PositiveInfinity;
    }

    private void TrySpawn(float y, Vector2 playerPosition, int direction)
    {
        if (y < 3 || y > GeneratedHighway.WindowLength - 7 || MathF.Abs(y - playerPosition.Y) < 11 ||
            _vehicles.Count(car => car.Driver.DirectionSign == direction) >= MaxVehiclesPerDirection ||
            _vehicles.Exists(car => car.Driver.DirectionSign == direction &&
                MathF.Abs(car.Car.Transform.Position.Y - y) < SpawnSpacing)) return;

        var random = direction > 0 ? _random : _opposingRandom;
        var usesRamp = direction < 0 && random.Next(3) == 0;
        var road = _road.TrafficRoadAt(y, direction, usesRamp);
        var laneCount = usesRamp ? 1 : Math.Min(road.LaneCount, _road.TrafficRoadAt(y + direction * 29, direction, false).LaneCount);
        var firstLane = random.Next(laneCount);
        for (var candidate = 0; candidate < laneCount; candidate++)
        {
            var lane = GeneratedHighway.FirstLane + (firstLane + candidate) % laneCount;
            if (direction > 0 && ObstacleDistance(y, lane) < 19) continue;
            var position = new Vector2(road.LaneCenter(lane), y);
            var heading = direction * Vector2.Normalize(new Vector2(
                _road.TrafficRoadAt(y + .5f, direction, usesRamp).LaneCenter(lane) -
                _road.TrafficRoadAt(y - .5f, direction, usesRamp).LaneCenter(lane), 1));
            if (!_collider.CanOccupy(position, heading) || !_collider.CanOccupy(position + heading * 1.4f, heading))
                continue;
            var cruise = random.Next(64, 97) * (_settings.Asphalt.MaxForwardSpeed / 96);
            var driver = new HighwayTrafficDriver(lane, cruise, new Random(random.Next()), direction, usesRamp);
            var car = new CarObject(driver, driver, _road.NavigationMap, _settings)
                { Transform = new Transform { Position = position, Rotation = heading } };
            car.Controller.ResolveCarContact(position, heading * cruise);
            _vehicles.Add(new(++_nextId, car, driver));
            return;
        }
    }

    public void Dispose()
    {
        foreach (var vehicle in _vehicles) vehicle.Car.Dispose();
        _vehicles.Clear();
    }
}
