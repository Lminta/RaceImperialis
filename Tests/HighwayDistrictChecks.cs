using System.Numerics;
using RaceImperialis.Game;
using static RaceImperialis.Game.HighwayObjects;

internal static class HighwayDistrictChecks
{
    public static async Task<int> RunAsync(GameSceneLoader loader, GameplaySettings gameplay)
    {
        var (map, _) = await loader.LoadHighwayAsync(42);
        var count = 0;
        const int length = GeneratedHighway.SectionLength;
        (HighwayDistrict District, int Section, int[] Props, CivilianModel[] Models)[] districts =
        [
            (HighwayDistrict.Residential, 0, [GothicHouse, HoodedPedestrian, NeighborhoodGate, ResidentialFence],
                [CivilianModel.Sedan, CivilianModel.Hatchback]),
            (HighwayDistrict.Industrial, 15, [FoundryBasilica, ParkedTruck, FoundryChimney, FoundryPanel],
                [CivilianModel.Wagon, CivilianModel.Sedan]),
            (HighwayDistrict.Agricultural, 27, [Granary, Wheat, WindPump, FieldWall],
                [CivilianModel.Wagon, CivilianModel.Hatchback])
        ];

        foreach (var (district, section, props, models) in districts)
        {
            while (map.FirstSection < section - 3)
            {
                var position = new Vector2(map.RoadAt(194).Center, 194);
                map.TryAdvance(ref position);
            }
            var y = (section - map.FirstSection) * length + 16;
            map.UpdateDistrict(y);
            Check(map.District == district && map.RendererMap.Sky == HighwayDaylight.For(HighwayDayPhase.Day, district).Sky,
                $"The {district} road did not choose its own daylight panorama.");
            var placed = map.WorldMap.SelectMany(column => column).ToHashSet();
            Check(props.All(placed.Contains), $"The {district} district did not place its complete roadside kit.");

            using var traffic = new HighwayTraffic(map, gameplay.Traffic, gameplay.Car, new(map.RoadAt(y).Center, y));
            var localTraffic = traffic.Vehicles.Where(vehicle => map.DistrictAt(vehicle.Car.Transform.Position.Y) == district).ToArray();
            Check(localTraffic.Length >= 2 && localTraffic.All(vehicle => models.Contains(vehicle.Model)),
                $"The {district} district used traffic from outside its spawn pool.");
        }

        var route = new HighwayRoute(42);
        for (var section = -36; section < 36; section++)
        {
            var before = route.GetSection(section);
            var after = route.GetSection(section + 1);
            if (before.Environment == after.Environment) continue;
            Check(Vector2.Distance(CrossSection(before.Road, 1), CrossSection(after.Road, 0)) < .0001f &&
                  Vector2.Distance(CrossSection(before.Opposing, 1), CrossSection(after.Opposing, 0)) < .0001f,
                "Adjacent district fragments did not connect both carriageways at the join.");
        }
        Check(HighwayDaylight.For(HighwayDayPhase.Night, HighwayDistrict.Agricultural).Lighting.SkyBrightness <
              HighwayDaylight.For(HighwayDayPhase.Day, HighwayDistrict.Agricultural).Lighting.SkyBrightness,
            "The agricultural sky stopped responding to time of day.");
        return count;

        static Vector2 CrossSection(RoadSection section, float t)
        {
            var road = section.Sample(t);
            return new(road.Center, road.HalfWidth);
        }

        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            count++;
        }
    }
}
