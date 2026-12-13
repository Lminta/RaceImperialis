using System.Numerics;
using WolfSlop.Engine.Core;
using WolfSlop.Engine.Physics;

namespace RaceImperialis.Game;

internal enum CivilianModel { Wagon, Sedan, Hatchback }

internal sealed class HighwayTraffic : IDisposable
{
    internal sealed class Vehicle
    {
        public int Id { get; }
        public CarObject Car { get; }
        public HighwayTrafficDriver Driver { get; }
        public CivilianModel Model { get; }
        public bool Wrecked { get; private set; }

        public Vehicle(int id, CarObject car, HighwayTrafficDriver driver, CivilianModel model, float wallWreckSpeed)
        {
            Id = id;
            Car = car;
            Driver = driver;
            Model = model;
            // A fixed obstacle needs less closing speed to disable a civilian car.
            car.Controller.WorldImpact += impact =>
            {
                if (impact.Speed >= wallWreckSpeed) Wrecked = true;
            };
        }

        public void Update(float milliseconds)
        {
            if (Wrecked) return;
            Car.Update(milliseconds);
            // WorldImpact fires inside the controller. Stop at its resolved pose.
            if (Wrecked) Stop();
        }

        public void ObserveImpact(float speed, float threshold)
        {
            if (Wrecked || speed < threshold) return;
            Wrecked = true;
            Stop();
        }

        private void Stop() => Car.Controller.ResolveCarContact(Car.Transform.Position, Vector2.Zero);
    }

    internal const float MaxFrameMilliseconds = 100;
    private const float SpawnDistance = GeneratedHighway.MaxRenderDistance + 8;
    private const float RetireDistance = SpawnDistance + 9;
    private readonly HighwayTrafficSettings _traffic;
    private readonly float _meanCruiseSpeed;
    private readonly float _wreckSpeed;
    private readonly float _wallWreckSpeed;
    private readonly GeneratedHighway _road;
    private readonly CarSettings _settings;
    private readonly OrientedBoxCollider _collider;
    private readonly Random _random;
    private readonly Random _opposingRandom;
    private readonly List<Vehicle> _vehicles = [];
    private float _spawnCheck;
    private int _nextId;

    public HighwayTraffic(GeneratedHighway road, HighwayTrafficSettings traffic, CarSettings player, Vector2 playerPosition)
    {
        _road = road;
        _traffic = traffic;
        _wreckSpeed = traffic.WreckImpactKph / GameplaySettings.KilometersPerHourPerBlockPerSecond;
        _wallWreckSpeed = traffic.WallWreckImpactKph / GameplaySettings.KilometersPerHourPerBlockPerSecond;
        _settings = traffic.CreateCarSettings(player);
        _meanCruiseSpeed = (traffic.MinimumCruiseKph * .5f + traffic.MaximumCruiseKph * .5f)
            * (_settings.Asphalt.MaxForwardSpeed / traffic.MaximumCruiseKph);
        _collider = new(road.NavigationMap, _settings.Length, _settings.Width);
        _random = new(unchecked(road.Seed * 397 ^ 0x4f643a21));
        _opposingRandom = new(unchecked(road.Seed * 397 ^ 0x19a58c7d));
        for (var ahead = 18; ahead <= 122; ahead += 25)
        {
            TrySpawn(playerPosition.Y + ahead + _random.Next(4), playerPosition, 1);
            TrySpawn(playerPosition.Y + ahead + _opposingRandom.Next(4), playerPosition, -1);
        }
    }

    public IReadOnlyList<Vehicle> Vehicles => _vehicles;

    public void ResetTiming()
    {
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

    public void Step(CarObject player, List<SfxImpact> impacts, bool hornWarning, RunSession? run)
    {
        const float seconds = GameScene.StepMilliseconds / 1000;
        var playerPosition = player.Transform.Position;
        _spawnCheck -= seconds;
        if (_spawnCheck <= 0)
        {
            _spawnCheck = .65f;
            if (player.Controller.Velocity.Y < _meanCruiseSpeed)
                TrySpawn(playerPosition.Y - SpawnDistance, playerPosition, 1);
            TrySpawn(playerPosition.Y + SpawnDistance, playerPosition, 1);
            TrySpawn(playerPosition.Y + SpawnDistance, playerPosition, -1);
            if (player.Controller.Velocity.Y * -1 > _meanCruiseSpeed)
                TrySpawn(playerPosition.Y - SpawnDistance, playerPosition, -1);
        }

        Span<HighwayTrafficLane> lanes = stackalloc HighwayTrafficLane[GeneratedHighway.MaxLanes];
        foreach (var vehicle in _vehicles)
        {
            if (vehicle.Wrecked) continue;
            var playerPassing = ObserveLanes(vehicle, player, lanes, hornWarning);
            vehicle.Driver.Update(_road, vehicle.Car, lanes, seconds, playerPassing);
        }
        player.Update(GameScene.StepMilliseconds);
        foreach (var vehicle in _vehicles) vehicle.Update(GameScene.StepMilliseconds);

        for (var i = 0; i < _vehicles.Count; i++)
        {
            var vehicle = _vehicles[i];
            if (CarContact.Resolve(player, vehicle.Car, _road.NavigationMap, seconds, firstStopped: false,
                secondStopped: vehicle.Wrecked) is { } hit)
            {
                run?.Impact(vehicle.Id, hit.Speed);
                vehicle.ObserveImpact(hit.Speed, _wreckSpeed);
                player.Look.TriggerImpact(hit.Speed);
                if (impacts.Count < 64) impacts.Add(new(unchecked(1000 + vehicle.Id), hit.Position, "car", hit.Speed));
            }
            for (var j = i + 1; j < _vehicles.Count; j++)
            {
                var other = _vehicles[j];
                if (vehicle.Wrecked && other.Wrecked) continue;
                if (CarContact.Resolve(vehicle.Car, other.Car, _road.NavigationMap, seconds, vehicle.Wrecked, other.Wrecked) is { } collision)
                {
                    vehicle.ObserveImpact(collision.Speed, _wreckSpeed);
                    other.ObserveImpact(collision.Speed, _wreckSpeed);
                }
            }
        }

        for (var i = _vehicles.Count - 1; i >= 0; i--)
        {
            if (!_vehicles[i].Wrecked) run?.Passes.Observe(_road, player, _vehicles[i]);
            var y = _vehicles[i].Car.Transform.Position.Y;
            if (y >= 3 && y <= GeneratedHighway.WindowLength - 3 &&
                MathF.Abs(y - player.Transform.Position.Y) <= RetireDistance) continue;
            run?.Retire(_vehicles[i].Id);
            _vehicles[i].Car.Dispose();
            _vehicles.RemoveAt(i);
        }
    }

    private bool ObserveLanes(Vehicle vehicle, CarObject player, Span<HighwayTrafficLane> lanes, bool hornWarning)
    {
        var position = vehicle.Car.Transform.Position;
        var playerPosition = player.Transform.Position;
        var direction = vehicle.Driver.DirectionSign;
        var usesRamp = vehicle.Driver.UsesRamp;
        var playerRoad = _road.TrafficRoadAt(playerPosition.Y, direction, usesRamp);
        var playerVelocity = player.Controller.Velocity;
        var playerRoadAlongPath = _road.TrafficRoadAt(playerPosition.Y + playerVelocity.Y * .25f, direction, usesRamp);
        var playerLaneCoverage = (playerRoad.LaneSpacing + player.Settings.Width) * .5f + .10f;
        var vehicleSpeed = MathF.Max(0, direction * vehicle.Car.Controller.Velocity.Y);
        var gapToPlayer = direction * (playerPosition.Y - position.Y);
        var playerSpeed = direction * playerVelocity.Y;
        var closingSpeed = vehicleSpeed - playerSpeed;
        var bumperClearance = (player.Settings.Length + _settings.Length) * .5f;
        var bumperGap = gapToPlayer - bumperClearance;
        var timeToPlayer = gapToPlayer > 0 && closingSpeed > .5f ? MathF.Max(0, bumperGap / closingSpeed) : float.PositiveInfinity;
        var headOn = playerSpeed < -1 && -playerSpeed >= MathF.Abs(playerVelocity.X) * .85f;
        var collisionHorizon = headOn ? 3f : 1.75f;
        var toPlayer = playerPosition - position;
        var distance = toPlayer.Length();
        var canSeePlayer = distance <= 40 && (distance <= bumperClearance + 1.2f ||
            Vector2.Dot(toPlayer, vehicle.Car.Transform.Rotation) >= distance * .35f);
        var hornRange = MathF.Min(57 * _traffic.HornInfluence, GeneratedHighway.MaxRenderDistance);
        var canHearHorn = hornWarning && distance < hornRange &&
            Vector2.Dot(-toPlayer, player.Transform.Rotation) > distance * .38f;
        var unobstructed = (canSeePlayer || canHearHorn) && TrafficSight.IsClear(_road.RendererMap, position, playerPosition);
        var playerVisible = canSeePlayer && unobstructed;
        var hornAudible = canHearHorn && unobstructed;
        var playerPassing = playerVisible && playerSpeed > vehicleSpeed + .4f &&
            gapToPlayer >= -bumperClearance && gapToPlayer < 12 && MathF.Abs(toPlayer.X) < playerRoad.LaneSpacing * 1.65f;
        var collisionWidth = (player.Settings.Width + _settings.Width) * .5f + .16f;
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

            if ((playerVisible || hornAudible) && playerRoad.WidthOfLane(lane) >= GeneratedHighway.MinimumMergeLaneWidth)
            {
                var laneCenter = playerRoad.LaneCenter(lane);
                var offset = playerPosition.X - laneCenter;
                if (playerVisible && MathF.Abs(offset) < playerLaneCoverage)
                {
                    var occupied = ObserveVehicle(observation, gapToPlayer, playerSpeed, vehicleSpeed);
                    observation = gapToPlayer > 0 && closingSpeed > .25f && MathF.Abs(offset) < collisionWidth
                        ? occupied : observation with { CanEnter = occupied.CanEnter };
                }

                // Predict the player's lateral movement relative to the lane so a road bend alone does not look like a swerve.
                var lateralSpeed = playerVelocity.X - (playerRoadAlongPath.LaneCenter(lane) - laneCenter) * 4;
                var projectedOffset = offset + lateralSpeed * MathF.Min(timeToPlayer, 1.1f);
                var crossingAlongside = !playerPassing && MathF.Abs(gapToPlayer) < bumperClearance + .8f &&
                    MathF.Abs(offset) >= collisionWidth && MathF.Abs(offset + lateralSpeed * .55f) < collisionWidth;
                var collisionAhead = timeToPlayer < collisionHorizon &&
                    MathF.Abs(projectedOffset) < collisionWidth + .18f * MathF.Abs(lateralSpeed);
                if (playerVisible && (crossingAlongside || collisionAhead))
                {
                    var warning = headOn && MathF.Abs(offset) < collisionWidth
                        ? (crossingAlongside || timeToPlayer <= 2.25f ? PlayerWarning.ImminentHeadOn : PlayerWarning.HeadOn)
                        : (crossingAlongside || timeToPlayer <= 1.15f ? PlayerWarning.Imminent : PlayerWarning.Collision);
                    var sideOfApproach = MathF.Abs(offset) >= collisionWidth ? offset : projectedOffset;
                    var escapeSide = MathF.Abs(sideOfApproach) > .12f ? -Math.Sign(sideOfApproach) : direction;
                    observation = observation with { Warning = warning, EscapeSide = escapeSide };
                }
                else if (hornAudible && (MathF.Abs(offset) < playerLaneCoverage ||
                    MathF.Abs(offset + lateralSpeed * .65f) < collisionWidth))
                    observation = observation with { Warning = PlayerWarning.Horn,
                        EscapeSide = MathF.Abs(offset) > .12f ? -Math.Sign(offset) : direction };
            }
            foreach (var other in _vehicles)
            {
                if (other.Id == vehicle.Id) continue;
                var otherPosition = other.Car.Transform.Position;
                if (other.Wrecked)
                {
                    var laneCenter = _road.TrafficRoadAt(otherPosition.Y, direction, usesRamp).LaneCenter(lane);
                    if (MathF.Abs(otherPosition.X - laneCenter) < collisionWidth)
                        observation = ObserveVehicle(observation, direction * (otherPosition.Y - position.Y), 0, vehicleSpeed);
                    continue;
                }
                if (other.Driver.DirectionSign != direction ||
                    other.Driver.Lane != lane && other.Driver.TargetLane != lane) continue;
                if (other.Driver.UsesRamp != usesRamp &&
                    MathF.Abs(otherPosition.X - _road.TrafficRoadAt(otherPosition.Y, direction, usesRamp).LaneCenter(lane)) >
                    _settings.Width + .25f) continue;
                observation = ObserveVehicle(observation, direction * (otherPosition.Y - position.Y),
                    direction * other.Car.Controller.Velocity.Y, vehicleSpeed);
            }
            lanes[lane - GeneratedHighway.FirstLane] = observation;
        }
        return playerPassing;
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
            _vehicles.Count(car => car.Driver.DirectionSign == direction) >= _traffic.VehiclesPerDirection ||
            _vehicles.Exists(car => car.Driver.DirectionSign == direction &&
                MathF.Abs(car.Car.Transform.Position.Y - y) < _traffic.SpawnSpacing)) return;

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
            var cruise = random.Next(_traffic.MinimumCruiseKph, _traffic.MaximumCruiseKph + 1)
                * (_settings.Asphalt.MaxForwardSpeed / _traffic.MaximumCruiseKph);
            var driver = new HighwayTrafficDriver(lane, cruise, new Random(random.Next()), direction, usesRamp);
            var car = new CarObject(driver, driver, _road.NavigationMap, _settings)
                { Transform = new Transform { Position = position, Rotation = heading } };
            car.Controller.ResolveCarContact(position, heading * cruise);
            var id = ++_nextId;
            var model = HighwayDistricts.TrafficModel(_road.DistrictAt(y), HighwayGeometry.Mix(_road.Seed, id));
            _vehicles.Add(new(id, car, driver, model, _wallWreckSpeed));
            return;
        }
    }

    public void Dispose()
    {
        foreach (var vehicle in _vehicles) vehicle.Car.Dispose();
        _vehicles.Clear();
    }
}
