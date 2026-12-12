using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

internal static class HighwayDynamicLighting
{
    private const float TrafficHeadlightRange = 55;
    private const float TrafficTaillightRange = 22;
    private const int MaxLitTrafficCars = 8;
    private const float BeaconRange = 60;

    public static Light[] Capture(GeneratedHighway map, CarObject player, HighwayTraffic? traffic,
        Vector2 observer, double drivingSeconds)
    {
        if (!map.ArtificialLightsOn) return [];

        var lights = new List<Light>();
        AddCarLights(lights, player, isPlayer: true, showTaillights: true);
        if (traffic != null)
        {
            var nearby = traffic.Vehicles
                .Select(vehicle => (vehicle.Car, DistanceSquared: Vector2.DistanceSquared(vehicle.Car.Transform.Position, observer)))
                .Where(item => item.DistanceSquared <= TrafficHeadlightRange * TrafficHeadlightRange)
                .OrderBy(item => item.DistanceSquared)
                .Take(MaxLitTrafficCars);
            foreach (var (car, distanceSquared) in nearby)
                AddCarLights(lights, car, isPlayer: false, showTaillights: distanceSquared <= TrafficTaillightRange * TrafficTaillightRange);
        }

        foreach (var (section, position) in map.BarricadeBeacons)
        {
            if (Vector2.DistanceSquared(new(position.X, position.Y), observer) > BeaconRange * BeaconRange) continue;
            var phase = (drivingSeconds * 2.1 + section * .37) % 1;
            if (phase < 0) phase += 1;
            var pulse = phase < .20 ? 1f : phase < .34 ? .15f : phase < .50 ? .85f : .12f;
            lights.Add(Light.Point(position, new(1, .34f, .05f), 2.4f * pulse, 11, castShadows: true, falloffRadius: 1.2f));
        }

        return lights.ToArray();
    }

    private static void AddCarLights(List<Light> lights, CarObject car, bool isPlayer, bool showTaillights)
    {
        var pose = car.Transform;
        if (pose.Rotation.LengthSquared() <= 1e-6f) return;
        var forward = Vector2.Normalize(pose.Rotation);
        var front = pose.Position + forward * (car.Settings.Length * .48f);
        if (isPlayer)
        {
            var lateral = new Vector2(forward.Y, -forward.X) * (car.Settings.Width * .30f);
            var beam = Light.Spot(new(front - lateral, .28f), new(forward, -.07f), new(1, .96f, .84f),
                2.55f, 28, 15, 36, castShadows: true, falloffRadius: 3.4f);
            lights.Add(beam);
            lights.Add(beam with { Position = new(front + lateral, .28f) });
        }
        else
        {
            lights.Add(Light.Spot(new(front, .28f), new(forward, -.08f), new(1, .94f, .80f),
                2.05f, 20, 15, 34, falloffRadius: 2.4f));
        }

        if (!showTaillights) return;
        var rear = new Vector3(pose.Position - forward * (car.Settings.Length * .52f), .26f);
        var braking = Math.Clamp(car.Controller.Braking, 0f, 1f);
        var direction = new Vector3(-forward, -.25f);
        lights.Add(isPlayer
            ? Light.Spot(rear, direction, new(1, .12f, .06f), float.Lerp(.85f, 2.1f, braking),
                float.Lerp(4.2f, 7, braking), 38, 74, falloffRadius: .95f)
            : Light.Spot(rear, direction, new(1, .14f, .08f), float.Lerp(.65f, 1.6f, braking),
                float.Lerp(3.5f, 5.5f, braking), 38, 72, falloffRadius: .85f));
    }
}
