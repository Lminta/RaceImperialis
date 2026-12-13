using System.Numerics;
using RaceImperialis.Game;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.UI;

internal static class GameplayChecks
{
    public static async Task<int> RunAsync(string root)
    {
        var count = 0;
        void Check(bool value, string message)
        {
            count++;
            if (!value) throw new Exception(message);
        }

        var assets = new DirectoryAssetSource(Path.Combine(root, "RaceImperialis", "Content"));
        var settings = await assets.ReadJsonAsync<GameplaySettings>("gameplay-settings.json");
        settings.Validate();
        foreach (var invalid in new[]
        {
            settings with { Run = new() { DurationSeconds = double.NaN } },
            settings with { Inactivity = new() { TimeoutSeconds = 1, WarningSeconds = 2 } },
            settings with { Absolution = new() { SpeedBonusStepKph = 0 } },
            settings with { Absolution = new() { DonationChance = 1.1 } },
            settings with { Durability = new() { MinimumImpactKph = 260 } },
            settings with { Settlement = new() { EarlyExitReputation = -.1 } }
        })
        {
            try { invalid.Validate(); throw new Exception("Invalid run settings accepted."); }
            catch (InvalidDataException) { count++; }
        }

        var guaranteed = settings with { Absolution = new() { DonationChance = 1, MinimumDonation = 7, MaximumDonation = 7 } };
        var run = new RunSession(guaranteed, 42, 0);
        int ended = 0;
        run.RunEnded += _ => ended++;
        void Observe(int id, float gap, float x = 1, bool connected = true, double speed = 75) =>
            run.Passes.Observe(id, new(x, gap), 2, connected, speed);

        Observe(1, -3);
        Observe(1, 1, -1);
        Check(run.Rewards.Absolutions == 0, "A partial pass must not score.");
        run.Durability.Impact(1, 51, run.Seconds);
        Observe(1, 2.1f, -1);
        Check(run.Rewards is { Earned: 12, Money: 7, Absolutions: 1, Penalties: 4, Reputation: 8 },
            "A collision during a lane-changing pass must count both the penalty and the reward.");
        Observe(1, -3);
        Observe(1, 3);
        Observe(2, 3);
        Observe(2, -3, speed: -75);
        Observe(3, -3);
        Observe(3, 0, connected: false);
        Observe(3, 3);
        Observe(4, -3);
        Observe(4, 3, speed: -1);
        Check(run.Rewards is { Absolutions: 1, Money: 7, Penalties: 4 },
            "Repeated, separated and backward passes or being overtaken changed the rewards.");
        Observe(3, -4);
        Observe(3, 3, speed: .5);
        Check(run.Rewards is { Earned: 17, Money: 14 }, "A slow pass after the roads rejoin must pay base reputation.");
        run.ExitEarly();
        run.ExitEarly();
        run.Tick(40);
        Check(ended == 1 && run.Result is { Outcome: RunOutcome.EarlyExit, BankedReputation: 6, BankedMoney: 14 },
            "Early departure must settle once and round retained reputation down.");

        var blocked = new RunSession(settings, 42, 100);
        var warnings = new List<bool>();
        blocked.InactivityWarning += warnings.Add;
        for (var tick = 0; tick < 1200; tick++) blocked.Tick(100 + 9 * Math.Sin(tick * .1));
        Check(blocked.WarningSeconds == 5 && warnings.SequenceEqual([true]), "Moving in place evaded inactivity.");
        blocked.Tick(80);
        Check(blocked.WarningSeconds == null && warnings.SequenceEqual([true, false]), "Turning back must reset inactivity.");
        for (var tick = 0; tick < 1799; tick++) blocked.Tick(80);
        Check(blocked.Result == null, "The grace period after moving was too short.");
        blocked.Tick(80);
        Check(blocked.Result?.Outcome == RunOutcome.Inactive, "Parking should end the run.");
        var tie = new RunSession(settings with { Run = new() { DurationSeconds = 15 } }, 42, 0);
        for (var i = 0; i < 1800; i++) tie.Tick(0);
        Check(tie.Result?.Outcome == RunOutcome.Inactive, "Defeat must win ties with completion.");

        var wreck = new RunSession(guaranteed with { Run = new() { DurationSeconds = 1 } }, 42, 0);
        var health = wreck.Durability;
        var input = new DrivingInput(new FakeKeyboard { KeyState = new() { Left = true } }) { Durability = health };
        health.Impact(null, 10, 0);
        Check(health.Remaining == 100 && input.Steering == 1, "Minor scrapes should not change handling.");
        health.Impact(null, 130, .1);
        health.Impact(null, 110, .18);
        health.Impact(null, 130, .3);
        Check(health.Remaining == 50 && Math.Abs(input.Steering - .925) < .0001 && wreck.Rewards.Penalties == 0,
            "Wall scraping should count once and reduce steering without costing reputation.");
        wreck.Rewards.Overtake(new(1, 50));
        for (var tick = 0; tick < 119; tick++) wreck.Tick(0);
        wreck.Impact(null, 25);
        wreck.Tick(0);
        Check(wreck.Result is { Outcome: RunOutcome.Wrecked, BankedReputation: 0, BankedMoney: 7 },
            "Last-tick wreck should forfeit reputation and keep donations.");

        var noWarning = new RunSession(guaranteed with
        {
            Run = new() { DurationSeconds = 16 },
            Inactivity = new() { Enabled = false }
        }, 42, 0);
        noWarning.Durability.Impact(2, 60, 0);
        for (var tick = 0; tick < 1920; tick++) noWarning.Tick(0);
        Check(noWarning.Result is { Outcome: RunOutcome.Completed, Penalties: 5, BankedReputation: 0 },
            "Disabling inactivity should allow a timed finish, with no deduction from previously banked reputation.");

        var randomA = new RunSession(settings, 12, 0);
        var randomB = new RunSession(settings, 12, 0);
        for (var i = 1; i <= 30; i++)
        {
            randomA.Rewards.Overtake(new(i, 30));
            randomB.Rewards.Overtake(new(i, 30));
            Check(randomA.Rewards.Money == randomB.Rewards.Money, "Donation rolls diverged for matching seeds.");
        }

        var graphics = new RendererSettings();
        async Task<GameScene> Load(GameplaySettings options, HighwaySmokeDriver? driver = null)
        {
            var loaded = await new GameSceneLoader(assets, graphics, options).LoadHighwayAsync(GeneratedHighway.DefaultSeed);
            return new(loaded.Map, loaded.Character, driver is null ? new FakeKeyboard() : driver, new FakeMouse(), graphics, options);
        }

        var shortRun = guaranteed with { Run = new() { DurationSeconds = 8 } };
        var driver = new HighwaySmokeDriver();
        using var scene = await Load(shortRun, driver);
        var session = scene.BeginRun();
        var origin = scene.Map.FirstSection;
        using var hud = new ExampleHud();
        hud.BindRun(session);
        var sizes = new Vector2[] { new(640, 360), new(800, 600), new(1920, 1080) };
        foreach (var size in sizes)
        {
            foreach (var chase in new[] { false, true })
            {
                scene.Player.Camera.ThirdPerson = chase;
                hud.Update(scene, scene.CaptureFrame(), size, 60);
                var nodes = hud.Document.BuildFrame(size).Nodes.ToDictionary(node => node.Id);
                Check(!nodes.ContainsKey("run-clock") && (chase
                    ? nodes["speed-fuel"].Content == "FUEL 100%" && !nodes.ContainsKey("view.log")
                    : nodes["view.fuel-percent"].Content == "100%" && !nodes.ContainsKey("run-hud") &&
                        nodes["view.log-entry-0"].Content == "RUN STARTED"),
                    "Fuel belongs beside speed, and the event log belongs on the dashboard.");
                Check(chase
                    ? !nodes.ContainsKey("view.run-bezel") && nodes.ContainsKey("run-rep") &&
                        nodes.ContainsKey("run-donations") && nodes.ContainsKey("run-health")
                    : nodes["view.run-durability"].Content == "100%" && nodes["view.run-money"].Content == "0" &&
                        nodes["view.run-reputation"].Content == "0" && !nodes.ContainsKey("run-rep") &&
                        !nodes.ContainsKey("run-donations") && !nodes.ContainsKey("run-health"),
                    "Only the active camera's run instruments should be visible.");
                if (!chase)
                {
                    var indicators = nodes["view.run-display"];
                    var history = nodes["view.log"];
                    Check(indicators.Transform.F + indicators.Height * indicators.Transform.D <= history.Transform.F &&
                        !nodes.ContainsKey("view.log-label"),
                        "The indicators should sit above the unlabeled event history.");
                }
            }
        }
        scene.Player.Camera.ThirdPerson = false;
        scene.SetPaused(true);
        scene.Update(100);
        Check(session.Seconds == 0 && session.FuelFraction == 1, "Paused session consumed fuel.");
        scene.SetPaused(false);
        for (var frame = 0; frame < 240; frame++)
        {
            driver.Update(scene);
            scene.Update(1000f / 30);
            if (frame == 190)
            {
                hud.Update(scene, scene.CaptureFrame(), sizes[0], 60);
                var nodes = hud.Document.BuildFrame(sizes[0]).Nodes.ToDictionary(node => node.Id);
                Check(session.Rewards.Money > 0 && nodes["view.run-money"].Content == session.Rewards.Money.ToString() &&
                    nodes["view.run-reputation"].Content == session.Rewards.Reputation.ToString(),
                    "The cockpit should show live run earnings after a pass.");
                Check(nodes["view.log-entry-0"].Content!.StartsWith("ABSOLVED") &&
                    nodes["view.log-entry-1"].Content == "RUN STARTED" && !nodes.ContainsKey("run-reward") &&
                    nodes["view.fuel-percent"].Content == $"{Math.Ceiling(session.FuelFraction * 100)}%" &&
                    session.FuelFraction < .25, "Results should go into the persistent log while fuel drains beside speed.");
            }
        }
        Check(session.Result is { Outcome: RunOutcome.Completed, Seconds: 8, Absolutions: > 0, BankedMoney: > 0 } &&
            session.FuelFraction == 0 && scene.Map.FirstSection != origin,
            "A real highway run failed to survive a rebase, score or settle with an empty tank.");
        var finished = scene.PlayerPose;
        scene.Update(100);
        Check(scene.PlayerPose == finished, "A finished run kept driving.");

        using var empty = await Load(settings with { Traffic = new() { VehiclesPerDirection = 0 } });
        var idle = empty.BeginRun();
        for (var i = 0; i < 60; i++) empty.Update(250);
        Check(idle.Result?.Outcome == RunOutcome.Inactive, "Inactivity must work without civilian traffic.");

        using var crash = await Load(settings);
        var contact = crash.BeginRun();
        using var crashHud = new ExampleHud();
        crashHud.BindRun(contact);
        var civilian = crash.Traffic!.Vehicles.First(v => v.Driver.DirectionSign > 0).Car;
        var pose = civilian.Transform;
        var gap = (crash.Player.Settings.Length + civilian.Settings.Length) * .5f + .05f;
        crash.Player.Controller.ResolveCarContact(pose.Position - gap * pose.Rotation, pose.Rotation * 18);
        crash.Update(1000f / 60);
        Check(contact.Rewards.Penalties > 0 && contact.Durability.Fraction < 1, "Car contact didn't reach both systems.");
        crashHud.Update(crash, crash.CaptureFrame(), sizes[0], 60);
        var damageNodes = crashHud.Document.BuildFrame(sizes[0]).Nodes.ToDictionary(node => node.Id);
        Check(damageNodes["view.run-durability"].Content == $"{Math.Ceiling(contact.Durability.Fraction * 100)}%" &&
            damageNodes["view.run-reputation"].Content == contact.Rewards.Reputation.ToString() &&
            damageNodes["view.log-entry-0"].Content!.StartsWith("IMPACT") && !damageNodes.ContainsKey("run-impact"),
            "The dashboard should log damage and reputation deductions without a popup.");
        var impactLine = damageNodes["view.log-entry-0"].Content;
        for (var i = 1; i <= 3; i++)
        {
            contact.Rewards.Overtake(new(i, i * 10));
        }
        var logNodes = crashHud.Document.BuildFrame(sizes[0]).Nodes.ToDictionary(node => node.Id);
        Check(logNodes["view.log-entry-0"].Content!.StartsWith("ABSOLVED  +8 REP") &&
            logNodes["view.log-entry-1"].Content!.StartsWith("ABSOLVED  +7 REP") &&
            logNodes["view.log-entry-2"].Content!.StartsWith("ABSOLVED  +6 REP") &&
            logNodes["view.log-entry-3"].Content == impactLine,
            "A new log entry should push the older entries down and drop the oldest when full.");

        using var damageScene = await Load(settings with { Traffic = settings.Traffic with { WreckImpactKph = 100 } });
        var damageRun = damageScene.BeginRun();
        var damageTextures = damageScene.Character.AddTextures(damageScene.Map.RendererMap.Textures).Layers;
        using var damageHud = new ExampleHud();
        damageHud.BindRun(damageRun);
        var playerStages = new[]
        {
            (0, VehicleDamageStage.Good, ""),
            (85, VehicleDamageStage.Slight, "-slight"),
            (192, VehicleDamageStage.Heavy, "-heavy")
        };
        foreach (var (speed, stage, suffix) in playerStages)
        {
            damageRun.Durability.Impact(null, speed, 0);
            damageScene.Player.Camera.ThirdPerson = false;
            var view = damageScene.CaptureFrame();
            damageHud.Update(damageScene, view, sizes[0], 60);
            var interior = damageHud.Document.BuildFrame(sizes[0]).Nodes.Single(node => node.Id == "view.cockpit");
            var hoodPath = suffix.Length == 0 ? "textures/highway/car/capital-car-hood.png"
                : $"textures/highway/damage/hood{suffix}.png";
            Check(damageScene.PlayerDamage == stage && view.Hood is {} hood &&
                damageTextures[hood.TextureLayer] == hoodPath && view.RaisedHood == null &&
                interior.Source?.EndsWith($"cockpit{suffix}.png") == true,
                "Cockpit and hood must select the same durability stage.");
            damageScene.Player.Camera.ThirdPerson = true;
            Check(damageScene.CaptureFrame().Character is {} body &&
                damageTextures[body.TextureLayer]!.EndsWith($"atlas{suffix}.png"),
                "Chase view must select the same durability stage as the hood.");
        }

        var target = damageScene.Traffic!.Vehicles.First(vehicle => vehicle.Driver.DirectionSign > 0);
        target.ObserveImpact(2, 10);
        Check(!target.Wrecked, "An ordinary collision must leave a civilian drivable.");
        var targetPose = target.Car.Transform;
        var targetGap = (damageScene.Player.Settings.Length + target.Car.Settings.Length) * .5f + .08f;
        damageScene.Player.Transform = damageScene.Player.Transform with { Rotation = targetPose.Rotation };
        damageScene.Player.Controller.ResolveCarContact(targetPose.Position - targetPose.Rotation * targetGap,
            targetPose.Rotation * 22);
        damageScene.Update(1000f / 60);
        var stopped = target.Car.Transform;
        damageScene.Update(1000f / 30);
        var targetIndex = damageScene.Traffic.Vehicles.ToList().IndexOf(target);
        Check(target.Wrecked && target.Car.Controller.Speed == 0 && target.Car.Transform.Position == stopped.Position &&
            damageTextures[damageScene.CaptureFrame().Traffic[targetIndex].TextureLayer]!.EndsWith("-atlas-wrecked.png"),
            "A severe player collision must leave a stationary civilian wreck using its damaged atlas.");

        damageRun.Durability.Impact(null, 280, damageRun.Seconds);
        damageScene.Update(1000f / 60);
        Check(damageRun.Result?.Outcome == RunOutcome.Wrecked && damageScene.Player.Controller.Speed == 0 &&
            damageScene.CaptureFrame().Character is {} wreckedBody &&
            damageTextures[wreckedBody.TextureLayer]!.EndsWith("-atlas-wrecked.png"),
            "A wreck must stop the player and remain visible as a damaged chase sprite.");
        damageScene.Player.Camera.ThirdPerson = false;
        var wreckView = damageScene.CaptureFrame();
        damageHud.Update(damageScene, wreckView, sizes[0], 60);
        Check(wreckView.Hood is { Kind: SpriteKind.GroundPlane } bay &&
            wreckView.RaisedHood is { Kind: SpriteKind.DirectionalPlane } opened && opened.Elevation > bay.Elevation &&
            damageTextures[bay.TextureLayer]!.EndsWith("/engine-bay.png") &&
            damageTextures[opened.TextureLayer]!.EndsWith("/raised-hood.png") &&
            damageHud.Document.BuildFrame(sizes[0]).Nodes.Single(node => node.Id == "view.cockpit")
                .Source?.EndsWith("/cockpit-wrecked.png") == true,
            "A cockpit wreck should replace the interior and expose the bay below the raised hood.");
        for (var i = 0; i < 3; i++) damageScene.UpdateWreckCamera(.25f);
        foreach (var display in new[]
        {
            new RendererSettings(1920, 1080) { FovDegrees = 90 },
            new RendererSettings(800, 600) { FovDegrees = 130 },
            new RendererSettings(3440, 1440) { FovDegrees = 100 }
        })
        {
            damageScene.ApplyGraphicsSettings(display);
            var frame = damageScene.CaptureFrame();
            var raised = frame.RaisedHood!.Value;
            var depth = Vector2.Dot(raised.Position - frame.Position, damageScene.PlayerPose.Direction);
            var halfVisibleWidth = depth * display.CameraPlaneScale;
            var halfVisibleHeight = halfVisibleWidth / display.AR;
            Check(depth > 0 && depth <= damageScene.Player.Settings.Length * .17f &&
                (display.FovDegrees != 90 || depth >= damageScene.Player.Settings.Length * .14f) &&
                raised.Scale.X * .5f > halfVisibleWidth &&
                raised.Scale.Y * .5f - MathF.Abs(raised.Elevation - frame.Elevation) > halfVisibleHeight,
                "The raised hood must sit forward of the windshield and cover the view at different fields of view.");
        }

        using var encounters = await Load(settings);
        var road = encounters.Map;
        var tracker = new OvertakeTracker();
        var passes = new List<int>();
        tracker.Overtaken += pass => passes.Add(pass.VehicleId);
        var north = encounters.Traffic!.Vehicles.First(v => v.Driver.DirectionSign > 0);
        var south = encounters.Traffic.Vehicles.First(v => v.Driver.DirectionSign < 0 && !v.Driver.UsesRamp);
        var y = encounters.PlayerPose.Position.Y;

        void Pass(HighwayTraffic.Vehicle vehicle, float playerX, int direction)
        {
            var car = vehicle.Car;
            var heading = vehicle.Driver.DirectionSign;
            var center = road.TrafficRoadAt(y, heading, false).Center;
            car.Controller.ResolveCarContact(new(center, y), new(0, heading * 5));
            var player = encounters.Player;
            player.Transform = player.Transform with { Rotation = new(0, direction) };
            foreach (var gap in new[] { -3f, 0, 3f })
            {
                player.Controller.ResolveCarContact(new(playerX, y + direction * gap), new(0, direction * 12));
                tracker.Observe(road, player, vehicle);
            }
        }

        Pass(south, road.RoadAt(y).Center, 1);
        Check(passes.Count == 0, "Oncoming traffic was absolved.");
        Pass(south, road.OpposingRoadAt(y).Center + 1, -1);
        Pass(north, road.OpposingRoadAt(y).Center, 1);
        Check(passes.SequenceEqual([south.Id, north.Id]), "Opposite travel direction or passing across paint failed.");
        var divided = (2 - road.FirstSection) * GeneratedHighway.SectionLength + 18;
        Check(!road.ConnectedAcrossRoad(divided, road.RoadAt(divided).Center, road.OpposingRoadAt(divided).Center),
            "A transparent median counted as a connected road.");
        var junctionY = (10 - road.FirstSection) * GeneratedHighway.SectionLength + 24;
        var junction = new Vector2(road.RoadAt(junctionY).Center, junctionY);
        road.TryAdvance(ref junction);
        var split = junction.Y;
        var merge = (12 - road.FirstSection) * GeneratedHighway.SectionLength + 45;
        Check(!road.ConnectedAcrossRoad(split, road.RampAt(split)!.Value.Center, road.RoadAt(split).Center) &&
            road.ConnectedAcrossRoad(merge, road.RampAt(merge)!.Value.Center, road.RoadAt(merge).Center),
            "Separate ramp and downstream merge should have different overtake eligibility.");

        using var barrier = await Load(settings);
        var barrierRun = barrier.BeginRun();
        barrier.Player.Transform = barrier.Player.Transform with { Rotation = Vector2.UnitX };
        barrier.Player.Controller.ResolveCarContact(barrier.Player.Transform.Position, Vector2.UnitX * 22);
        for (var frame = 0; frame < 10; frame++) barrier.Update(50);
        Check(barrierRun.Durability.Remaining < 100 && barrierRun.Rewards.Penalties == 0,
            "An actual wall hit should damage only the car.");

        var directory = Path.Combine(Path.GetTempPath(), $"race-profile-{Guid.NewGuid():N}");
        var path = Path.Combine(directory, "profile.json");
        try
        {
            var store = new ProfileStore(path);
            store.Load();
            Check(store.Warning == null && store.Current == new PlayerProfile(), "A missing profile should start fresh.");
            store.Bank(session.Result!);
            store.Bank(run.Result!);
            var restored = new ProfileStore(path);
            restored.Load();
            Check(restored.Current == store.Current && restored.Current.CompletedRuns == 1 &&
                restored.Current.Reputation == session.Result!.BankedReputation + 6 &&
                restored.Current.Absolutions == session.Result.Absolutions + 2, "Profile did not preserve settlement.");
            await File.WriteAllTextAsync(path, "broken");
            var broken = new ProfileStore(path);
            broken.Load();
            broken.Bank(session.Result!);
            Check(broken.Warning != null && broken.Current.CompletedRuns == 1 && await File.ReadAllTextAsync(path) == "broken",
                "Unreadable progress must be preserved while the game continues in memory.");
            var unavailable = new ProfileStore(directory);
            unavailable.Bank(session.Result!);
            Check(unavailable.Warning != null && unavailable.Current.CompletedRuns == 1, "Write failure lost in-memory progress.");
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
        return count;
    }
}
