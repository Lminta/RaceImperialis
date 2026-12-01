using System.Numerics;
using WolfSlop.Engine.Core;
using WolfSlop.Engine.Physics;

namespace RaceImperialis.Game;

internal sealed class HighwayTraffic : IDisposable
{
    internal sealed record Vehicle(int Id, CarObject Car, HighwayTrafficDriver Driver);

    internal const int MaxVehicles = 14;
    private const float StepMilliseconds = 1000f / 120;
    private const float SpeedConversion = CarSettings.MetersPerBlock * 3.6f;
    private const float SpawnDistance = GeneratedHighway.MaxRenderDistance + 8;
    private const float RetireDistance = SpawnDistance + 9;
    private const float SpawnSpacing = 21;
    private readonly GeneratedHighway _road;
    private readonly CarSettings _settings;
    private readonly OrientedBoxCollider _collider;
    private readonly Random _random;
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
        for (var ahead = 18; ahead <= 122; ahead += 25)
            TrySpawn(playerPosition.Y + ahead + _random.Next(4), playerPosition);
    }

    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public static CarSettings CreateCarSettings(CarSettings player)
    {
        var maxSpeed = MathF.Min(96 / SpeedConversion, player.Asphalt.MaxForwardSpeed * .9f);
        return player with
        {
            Length = 1.27f, Width = .60f, Height = .52f, Wheelbase = .79f,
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
                TrySpawn(playerPosition.Y - SpawnDistance, playerPosition);
            TrySpawn(playerPosition.Y + SpawnDistance, playerPosition);
        }

        Span<HighwayTrafficLane> lanes = stackalloc HighwayTrafficLane[3];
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
        var playerRoad = _road.RoadAt(playerPosition.Y);
        var laneSpacing = playerRoad.HalfWidth * (2f / 3f);
        var playerLaneCoverage = (laneSpacing + player.Settings.Width) * .5f + .25f;
        var vehicleSpeed = MathF.Max(0, vehicle.Car.Controller.Velocity.Y);
        for (var lane = -1; lane <= 1; lane++)
        {
            var observation = new HighwayTrafficLane(true, false, float.PositiveInfinity);
            var obstacleDistance = ObstacleDistance(position.Y, lane);
            if (obstacleDistance <= 29)
            {
                var limit = MathF.Sqrt(7 * MathF.Max(0, obstacleDistance - 2.8f));
                observation = new(obstacleDistance > 23, true, limit);
            }

            var laneCenter = playerRoad.Center + lane * laneSpacing;
            if (MathF.Abs(playerPosition.X - laneCenter) < playerLaneCoverage)
                observation = ObserveVehicle(observation, playerPosition.Y - position.Y, player.Controller.Velocity.Y, vehicleSpeed);
            foreach (var other in _vehicles)
            {
                if (other.Id == vehicle.Id || other.Driver.Lane != lane && other.Driver.TargetLane != lane) continue;
                observation = ObserveVehicle(observation, other.Car.Transform.Position.Y - position.Y,
                    other.Car.Controller.Velocity.Y, vehicleSpeed);
            }
            lanes[lane + 1] = observation;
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

    private void TrySpawn(float y, Vector2 playerPosition)
    {
        if (_vehicles.Count >= MaxVehicles || y < 3 || y > GeneratedHighway.WindowLength - 7 ||
            MathF.Abs(y - playerPosition.Y) < 11 ||
            _vehicles.Exists(car => MathF.Abs(car.Car.Transform.Position.Y - y) < SpawnSpacing)) return;

        var firstLane = _random.Next(3);
        for (var candidate = 0; candidate < 3; candidate++)
        {
            var lane = (firstLane + candidate) % 3 - 1;
            if (ObstacleDistance(y, lane) < 19) continue;
            var position = HighwayTrafficDriver.LanePosition(_road, y, lane);
            var direction = Vector2.Normalize(HighwayTrafficDriver.LanePosition(_road, y + .5f, lane) -
                HighwayTrafficDriver.LanePosition(_road, y - .5f, lane));
            if (!_collider.CanOccupy(position, direction) || !_collider.CanOccupy(position + direction * 1.4f, direction))
                continue;
            var cruise = _random.Next(64, 97) * (_settings.Asphalt.MaxForwardSpeed / 96);
            var driver = new HighwayTrafficDriver(lane, cruise, new Random(_random.Next()));
            var car = new CarObject(driver, driver, _road.NavigationMap, _settings)
                { Transform = new Transform { Position = position, Rotation = direction } };
            car.Controller.ResolveCarContact(position, direction * cruise);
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
