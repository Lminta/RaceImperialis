using System.Numerics;
using RaceImperialis.Game;
using static RaceImperialis.Game.HighwayObjects;

internal static class HighwayDistrictChecks
{
    public static async Task<int> RunAsync(GameSceneLoader loader, GameplaySettings gameplay)
    {
        var (map, character) = await loader.LoadHighwayAsync(42);
        var textures = character.AddTextures(map.RendererMap.Textures);
        var count = 0;
        var angledFenceJoins = 0;
        const int length = GeneratedHighway.SectionLength;
        (HighwayDistrict District, int Section, int[] Props, CivilianModel[] Models)[] districts =
        [
            (HighwayDistrict.Residential, 0, [RowHouseWall, HoodedPedestrian, NeighborhoodGate, ResidentialFence],
                [CivilianModel.Sedan, CivilianModel.Hatchback]),
            (HighwayDistrict.Industrial, 15, [FoundryHallWall, FoundryWorker, ParkedTruck, FoundryChimney, FoundryPanel],
                [CivilianModel.Wagon, CivilianModel.Sedan]),
            (HighwayDistrict.Agricultural, 27, [GranaryWall, FieldWorker, Wheat, WindPump, FieldWall],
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
            Check(map.District == district, $"The {district} road did not report the current district.");
            var tiles = map.WorldMap;
            angledFenceJoins += CheckFenceJoins(map, tiles);
            var placed = tiles.SelectMany(column => column).ToHashSet();
            Check(props.All(placed.Contains), $"The {district} district did not place its complete roadside kit.");

            var buildings = (from column in Enumerable.Range(1, map.RendererMap.Width - 2)
                            from row in Enumerable.Range(1, map.RendererMap.Height - 2)
                            where tiles[column][row] == props[0]
                            select (column, row)).ToArray();
            Check(buildings.All(tile => !map.NavigationMap.IsWalkable(tile.column, tile.row) &&
                  map.RendererMap.UpperCells[tile.row * map.RendererMap.Width + tile.column].TopZ > 2f),
                $"The {district} buildings need solid foundations and upper floors.");

            var upper = buildings.Select(tile => map.RendererMap.UpperCells[tile.row * map.RendererMap.Width + tile.column]).ToArray();
            Check(upper.Select(cell => cell.MaterialIndex).Distinct().Count() >= 2 &&
                  upper.Max(cell => cell.TopZ) - upper.Min(cell => cell.TopZ) > 2f,
                $"The {district} should have varied façades and roof heights.");
            if (district == HighwayDistrict.Residential)
                Check(upper.Any(cell => cell.TopZ > 12f), "The residential skyline needs a tower behind low buildings.");

            var people = map.CapturePedestrians(0);
            var walking = map.CapturePedestrians(2);
            Check(people.Length > 0 && people.Zip(walking).Any(pair => pair.First.Position != pair.Second.Position) &&
                  people.Concat(walking).All(sprite => !map.NavigationMap.IsWalkable((int)sprite.Position.X, (int)sprite.Position.Y)),
                $"The {district} people should move along paths off the drivable road.");

            var parked = map.ParkedCars.Where(car => map.DistrictAt(car.Position.Y) == district).ToArray();
            Check(parked.Length > 0 && parked.All(car =>
            {
                var x = (int)car.Position.X;
                var row = (int)car.Position.Y;
                var sprite = ((RaceImperialis.Game.Player.HighwayCarAppearance)character).CreateParkedCarSprite(car);
                return tiles[x - 1][row] == SideStreetRoad && tiles[x][row] == SideStreetRoad &&
                    tiles[x + 1][row] == SideStreetRoad && !map.NavigationMap.IsWalkable(x, row) &&
                    sprite.Atlas?.Directions == 16 && textures.Layers[sprite.TextureLayer]?.Contains("peasant-", StringComparison.Ordinal) == true;
            }), $"The {district} should park directional civilian cars along its off-highway streets.");
            Check(people.Zip(walking).Any(pair => map.DistrictAt(pair.First.Position.Y) == district &&
                  pair.First.Position.X != pair.Second.Position.X && pair.First.Position.Y == pair.Second.Position.Y),
                $"The {district} side streets need pedestrians walking along the sidewalks.");

            using var traffic = new HighwayTraffic(map, gameplay.Traffic, gameplay.Car, new(map.RoadAt(y).Center, y));
            var localTraffic = traffic.Vehicles.Where(vehicle => map.DistrictAt(vehicle.Car.Transform.Position.Y) == district).ToArray();
            Check(localTraffic.Length >= 2 && localTraffic.All(vehicle => models.Contains(vehicle.Model)),
                $"The {district} district used traffic from outside its spawn pool.");
        }
        Check(angledFenceJoins > 0, "The district checks must exercise joined panels on bends.");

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

    private static int CheckFenceJoins(GeneratedHighway map, int[][] tiles)
    {
        var width = map.RendererMap.Width;
        var panels = map.RendererMap.Sprites.Where(sprite => sprite.OwnerCell != 0 &&
            tiles[X(sprite)][Row(sprite)] is ResidentialFence or NeighborhoodGate or FieldWall)
            .ToDictionary(sprite => (X(sprite), Row(sprite)));
        var angled = 0;
        foreach (var ((x, row), panel) in panels)
        {
            var next = Enumerable.Range(x - 2, 5).Select(column => panels.GetValueOrDefault((column, row + 1)))
                .FirstOrDefault(sprite => sprite.OwnerCell != 0);
            if (next.OwnerCell == 0) continue;
            if (Vector2.Distance(Edge(panel, 1), Edge(next, -1)) > .065f)
                throw new Exception("Adjacent roadside panels left a visual gap.");
            if (X(next) != x) angled++;
        }
        return angled;

        int X(Sprite sprite) => (int)(sprite.OwnerCell - 1) % width;
        int Row(Sprite sprite) => (int)(sprite.OwnerCell - 1) / width;

        static Vector2 Edge(Sprite panel, int direction)
        {
            var angle = (panel.ViewKind(0) >> 16) * (MathF.Tau / 65536);
            var axis = new Vector2(-MathF.Sin(angle), MathF.Cos(angle));
            return panel.Position + axis * (direction * panel.Scale.X * .5f);
        }
    }
}
