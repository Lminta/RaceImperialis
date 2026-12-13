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
        Vector2 observer, double drivingSeconds, bool highBeam = false, bool playerWrecked = false)
    {
        var runningLights = map.VehicleRunningLightsOn;
        var lights = new List<Light>();
        if (!playerWrecked)
            AddCarLights(lights, player, runningLights, isPlayer: true, showTaillights: true, highBeam: highBeam);
        if (traffic != null)
        {
            var range = runningLights ? TrafficHeadlightRange : TrafficTaillightRange;
            var nearby = traffic.Vehicles
                .Where(vehicle => !vehicle.Wrecked && (runningLights || vehicle.Car.Controller.Braking > 0))
                .Select(vehicle => (vehicle.Car, DistanceSquared: Vector2.DistanceSquared(vehicle.Car.Transform.Position, observer)))
                .Where(item => item.DistanceSquared <= range * range)
                .OrderBy(item => item.DistanceSquared)
                .Take(MaxLitTrafficCars);
            foreach (var (car, distanceSquared) in nearby)
                AddCarLights(lights, car, runningLights, isPlayer: false, showTaillights: distanceSquared <= TrafficTaillightRange * TrafficTaillightRange);
        }

        if (!map.ArtificialLightsOn) return lights.ToArray();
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

    private static void AddCarLights(List<Light> lights, CarObject car, bool runningLights, bool isPlayer, bool showTaillights,
        bool highBeam = false)
    {
        var braking = Math.Clamp(car.Controller.Braking, 0f, 1f);
        if (!runningLights && !highBeam && braking == 0) return;
        var pose = car.Transform;
        if (pose.Rotation.LengthSquared() <= 1e-6f) return;
        var forward = Vector2.Normalize(pose.Rotation);
        var right = new Vector2(forward.Y, -forward.X);
        if (runningLights || highBeam)
        {
            // Mount the sources at the height and spacing of the lenses in the straight-on car frames.
            var frontOffset = isPlayer ? car.Settings.Length * .5f - .001f : car.Settings.Length * .49f;
            var front = pose.Position + forward * frontOffset;
            var height = car.Settings.Height * (isPlayer ? .37f : .41f);
            var halfSpacing = car.Settings.Width * (isPlayer ? .31f : .32f);
            var headlight = isPlayer
                ? Light.Spot(new(front, height), new(forward, highBeam ? -.025f : -.07f), new(1, .96f, .84f),
                    highBeam ? 4.3f : 2.55f, highBeam ? 44 : 28, 15, 36, castShadows: true, falloffRadius: 3.4f)
                : Light.Spot(new(front, height), new(forward, -.08f), new(1, .94f, .80f),
                    1.025f, 20, 15, 34, falloffRadius: 2.4f);
            AddPair(headlight, halfSpacing);
        }

        if (!showTaillights || (!runningLights && braking == 0)) return;
        var rear = pose.Position - forward * (car.Settings.Length * .50f);
        var taillight = Light.Spot(new(rear, car.Settings.Height * (isPlayer ? .43f : .45f)),
            new(-forward, -.08f), new(1, .14f, .08f), float.Lerp(.055f, .18f, braking),
            float.Lerp(1.35f, 2.3f, braking), 22, 44, falloffRadius: .75f);
        AddPair(taillight, car.Settings.Width * (isPlayer ? .35f : .39f));

        void AddPair(Light light, float halfSpacing)
        {
            var offset = new Vector3(right * halfSpacing, 0);
            lights.Add(light with { Position = light.Position - offset });
            lights.Add(light with { Position = light.Position + offset });
        }
    }
}
