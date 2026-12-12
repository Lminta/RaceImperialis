using System.Numerics;
using RaceImperialis.Game;
using WolfSlop.Engine.Physics;

internal static class OpposingHighwayChecks
{
    public static async Task<int> RunAsync(GameSceneLoader loader, GameplaySettings gameplay)
    {
        const int seed = 1942;
        var direct = (await loader.LoadHighwayAsync(seed)).Map;
        var andRamp = (await loader.LoadHighwayAsync(seed)).Map;
        var passed = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
            passed++;
        }

        var collider = new OrientedBoxCollider(direct.NavigationMap, gameplay.Car.Length, gameplay.Car.Width);
        var opening = direct.Spawn.Y;
        var crossing = collider.MoveAndSlide(new(direct.RoadAt(opening).Center, opening), -Vector2.UnitX,
            new(direct.OpposingRoadAt(opening).Center - direct.RoadAt(opening).Center, 0), 0, -Vector2.UnitX);
        Check(!crossing.Collided && MathF.Abs(crossing.Position.X - direct.OpposingRoadAt(opening).Center) < .01f,
            "The painted median did not let a car cross to the opposing side.");

        // Walk the bounded window through the first junction on each route.
        for (var section = 1; section <= 13; section++)
        {
            var y = (section - direct.FirstSection) * GeneratedHighway.SectionLength;
            var rampY = (section - andRamp.FirstSection) * GeneratedHighway.SectionLength;
            var staying = new Vector2(direct.OpposingRoadAt(y).Center, y);
            var exiting = new Vector2(andRamp.OpposingRampAt(rampY)?.Center ?? andRamp.OpposingRoadAt(rampY).Center, rampY);
            var distance = direct.DistanceAt(staying);
            Check(direct.TryAdvance(ref staying) && andRamp.TryAdvance(ref exiting) &&
                    direct.DistanceAt(staying) == distance && andRamp.DistanceAt(exiting) == distance,
                "A carriageway choice did not stream while preserving the player's position.");
            if (section is 2 or 5)
            {
                var middle = staying.Y + 24;
                var start = direct.OpposingRoadAt(middle).Center;
                var finish = direct.RoadAt(middle).Center;
                var blocked = collider.MoveAndSlide(new(start, middle), Vector2.UnitX,
                    new(finish - start, 0), 0, Vector2.UnitX);
                Check(blocked.Collided && blocked.Position.X < finish - 1,
                    "A player crossed a solid or separated median.");
                Check(collider.CanOccupy(new(start, middle), Vector2.UnitY),
                    "The opposing side became undrivable alongside the median.");
            }
        }
        var roadY = (13 - direct.FirstSection) * GeneratedHighway.SectionLength;
        Check(Enumerable.Range(0, GeneratedHighway.SectionLength * 2).Any(row =>
                direct.OpposingRoadAt(roadY + row) != andRamp.OpposingRoadAt(roadY + row)),
            "Taking the opposing ramp did not choose a different opposing road beyond the junction.");

        var turnaround = (await loader.LoadHighwayAsync(seed)).Map;
        var startSection = turnaround.FirstSection;
        var startLayout = turnaround.WorldMap;
        MoveTo(27);
        var northLayout = turnaround.WorldMap;
        MoveTo(startSection);
        Check(startLayout.Zip(turnaround.WorldMap).Any(pair => !pair.First.SequenceEqual(pair.Second)),
            "Turning south did not generate fresh road beyond the retained sections.");

        var southernStyles = new HashSet<GeneratedHighway.TunnelStyle>();
        MoveTo(-36, southernStyles);
        Check(southernStyles.SetEquals(Enum.GetValues<GeneratedHighway.TunnelStyle>()),
            "Driving south from the start did not generate all tunnel styles.");
        MoveTo(27);
        Check(northLayout.Zip(turnaround.WorldMap).Any(pair => !pair.First.SequenceEqual(pair.Second)),
            "Turning back north did not generate fresh road beyond the retained sections.");

        // Drive an actual southbound NPC through its ramp, including the reverse window rebase.
        var npcMap = (await loader.LoadHighwayAsync(seed)).Map;
        for (var section = 1; section <= 13; section++)
        {
            var y = (section - npcMap.FirstSection) * GeneratedHighway.SectionLength;
            var position = new Vector2(npcMap.RoadAt(y).Center, y);
            npcMap.TryAdvance(ref position);
        }
        var settings = gameplay.Traffic.CreateCarSettings(gameplay.Car);
        var npcDriver = new HighwayTrafficDriver(GeneratedHighway.FirstLane, 7, new Random(seed), -1, usesRamp: true);
        using var npc = new CarObject(npcDriver, npcDriver, npcMap.NavigationMap, settings);
        const int lastSection = 13;
        var npcY = (lastSection - npcMap.FirstSection) * GeneratedHighway.SectionLength + 6;
        var npcX = npcMap.OpposingRoadAt(npcY).LaneCenter(GeneratedHighway.FirstLane);
        npc.Transform = npc.Transform with { Position = new(npcX, npcY), Rotation = -Vector2.UnitY };
        npc.Controller.ResolveCarContact(npc.Transform.Position, -Vector2.UnitY * 7);
        var observations = Enumerable.Repeat(new HighwayTrafficLane(false, false, float.PositiveInfinity),
            GeneratedHighway.MaxLanes).ToArray();
        var sawRamp = false;
        var wentBack = false;
        for (var frame = 0; frame < 2800; frame++)
        {
            npcDriver.Update(npcMap, npc, observations, 1f / 60);
            npc.Update(1000f / 60);
            var position = npc.Transform.Position;
            var distance = npcMap.DistanceAt(position);
            if (npcMap.TryAdvance(ref position))
            {
                wentBack = true;
                Check(Math.Abs(npcMap.DistanceAt(position) - distance) < .00002, "The southbound rebase moved the car in world space.");
                npc.Transform = npc.Transform with { Position = position };
            }

            var ramp = npcMap.OpposingRampAt(position.Y);
            var opposing = npcMap.OpposingRoadAt(position.Y);
            if (ramp is { } active && opposing.Center - active.Center > 5)
            {
                sawRamp = true;
                Check(MathF.Abs(position.X - active.Center) < 1.15f && npc.Controller.Velocity.Y < 0,
                    "The oncoming NPC left the opposing ramp or reversed direction.");
            }
            if (sawRamp && ramp == null)
            {
                Check(wentBack && MathF.Abs(position.X - opposing.LaneCenter(GeneratedHighway.FirstLane)) < 1.15f,
                    "The opposing ramp did not rejoin the southbound road.");
                return passed;
            }
        }
        throw new Exception("The southbound NPC did not complete the opposing ramp.");

        void MoveTo(long target, HashSet<GeneratedHighway.TunnelStyle>? tunnelStyles = null)
        {
            var direction = target.CompareTo(turnaround.FirstSection);
            const int length = GeneratedHighway.SectionLength;
            const int shared = GeneratedHighway.WindowLength - length - 2;
            while (turnaround.FirstSection != target)
            {
                var layout = turnaround.WorldMap;
                var oldFirst = turnaround.FirstSection;
                var y = direction > 0 ? 194f : 126f;
                var road = direction > 0 ? turnaround.RoadAt(y) : turnaround.OpposingRoadAt(y);
                var position = new Vector2(road.Center, y);
                var distance = turnaround.DistanceAt(position);
                Check(turnaround.TryAdvance(ref position) && turnaround.FirstSection == oldFirst + direction &&
                      turnaround.DistanceAt(position) == distance,
                    "Turning around broke streaming or moved the car in world space.");
                var oldOffset = direction > 0 ? length : 0;
                var newOffset = direction > 0 ? 0 : length;
                Check(layout.Zip(turnaround.WorldMap).All(pair => pair.First.AsSpan(oldOffset + 1, shared)
                        .SequenceEqual(pair.Second.AsSpan(newOffset + 1, shared))),
                    "Streaming after a turn changed sections still in the road buffer.");
                if (tunnelStyles != null && turnaround.TunnelStyleAt(turnaround.FirstSection) is { } style)
                    tunnelStyles.Add(style);
            }
        }
    }
}
