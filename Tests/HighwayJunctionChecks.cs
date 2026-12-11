using System.Numerics;
using RaceImperialis.Game;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Physics;

internal static class HighwayJunctionChecks
{
    public static async Task<int> RunAsync(GameSceneLoader loader, RendererSettings graphics, GameplaySettings gameplay)
    {
        const int seed = 1942;
        var main = await DriveAsync(seed, takeExit: false);
        var exit = await DriveAsync(seed, takeExit: true);
        var replay = await DriveAsync(seed, takeExit: true);
        var otherSide = await DriveAsync(GeneratedHighway.DefaultSeed, takeExit: true);
        if (main.NextRoad.SequenceEqual(exit.NextRoad))
            throw new Exception("Taking the exit did not change the downstream route.");
        if (!exit.NextRoad.SequenceEqual(replay.NextRoad))
            throw new Exception("Repeating the same seed and exit choice produced a different route.");
        if (exit.RampSide == otherSide.RampSide)
            throw new Exception("The junction test did not exercise exits on both sides.");
        return main.Checks + exit.Checks + replay.Checks + otherSide.Checks + 3;

        async Task<(List<GeneratedHighway.RoadCrossSection> NextRoad, int Checks, int RampSide)> DriveAsync(
            int seed, bool takeExit)
        {
            var loaded = await loader.LoadHighwayAsync(seed);
            var road = loaded.Map;
            var driver = new HighwaySmokeDriver(takeRamps: takeExit);
            using var scene = new GameScene(road, loaded.Character, driver, new FakeMouse(), graphics, gameplay, null,
                enableHighwayTraffic: false);
            var car = (CarObject)scene.Player;
            BoxImpact? impact = null;
            car.Controller.WorldImpact += hit => impact ??= hit;
            var junctionSeen = false;
            var separatedSeen = false;
            var downstreamStart = -1L;
            var rampSide = 0;
            var checkedRows = new HashSet<long>();
            var nextRoad = new List<GeneratedHighway.RoadCrossSection>();

            for (var frame = 0; frame < 4200; frame++)
            {
                driver.Update(scene);
                scene.Update(1000f / 60);
                var position = car.Transform.Position;
                if (impact is { } hit)
                    throw new Exception($"Junction drive hit a wall at {hit.CellX}, {hit.CellY}; exit={takeExit}, distance={road.DistanceAt(position):F1}, car={position}, speed={car.Controller.Speed:F2}, ramp={road.RampAt(position.Y)}.");

                if (road.RampAt(position.Y) is { } ramp)
                {
                    junctionSeen = true;
                    var highway = road.RoadAt(position.Y);
                    rampSide = MathF.Sign(ramp.Center - highway.Center);
                    var separated = MathF.Abs(highway.Center - ramp.Center) > highway.HalfWidth + ramp.HalfWidth + 2 * GeneratedHighway.WallClearance + 2;
                    if (separated)
                    {
                        separatedSeen = true;
                        var onRamp = MathF.Abs(position.X - ramp.Center) <= ramp.HalfWidth;
                        if (onRamp != takeExit)
                            throw new Exception("The driver did not stay on its chosen side of the divided junction.");
                    }
                    var row = (int)position.Y;
                    var globalRow = road.FirstSection * GeneratedHighway.SectionLength + row;
                    if (!checkedRows.Add(globalRow)) continue;
                    var paint = road.RendererMap.RampMarkings[row];
                    var rampAtRow = road.RampAt(row)!.Value;
                    if (ramp.LaneCount != 1 || Vector2.DistanceSquared(paint, new(rampAtRow.Center, rampAtRow.NominalHalfWidth)) > .000001f)
                        throw new Exception("The ramp lost its single lane or its markings disagreed with its geometry.");
                    if (separated)
                    {
                        var side = MathF.Sign(ramp.Center - highway.Center);
                        var shoulder = highway.Center + side * highway.HalfWidth;
                        var rampEdge = ramp.Center - side * ramp.HalfWidth;
                        var left = (int)MathF.Ceiling(MathF.Min(shoulder, rampEdge));
                        var right = (int)MathF.Floor(MathF.Max(shoulder, rampEdge));
                        if (!Enumerable.Range(left, right - left).Any(x => !road.NavigationMap.IsWalkable(x, row)))
                            throw new Exception("The middle barrier did not separate the ramp and the highway.");
                    }
                }
                else if (junctionSeen)
                {
                    var section = road.FirstSection + (long)(position.Y / GeneratedHighway.SectionLength);
                    if (downstreamStart < 0)
                    {
                        downstreamStart = section;
                        var start = (section - road.FirstSection) * GeneratedHighway.SectionLength;
                        for (var row = 0; row < 2 * GeneratedHighway.SectionLength; row++)
                            nextRoad.Add(road.RoadAt(start + row));
                    }
                    if (section >= downstreamStart + 2 && separatedSeen)
                        return (nextRoad, checkedRows.Count + 1, rampSide);
                }
            }
            throw new Exception($"The junction drive did not reach the downstream highway; seed={seed}, exit={takeExit}, distance={road.DistanceAt(car.Transform.Position):F1}.");
        }
    }
}
