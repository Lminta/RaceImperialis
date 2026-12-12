using System.Diagnostics;
using System.Numerics;
using SDL3;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.Input;
using WolfSlop.Engine.Sdl.UI;

public static class NativeGame
{
    public static int Run(string[] args)
    {
        try
        {
            GpuDevice.Check(SDL.Init(SDL.InitFlags.Video | SDL.InitFlags.Audio | SDL.InitFlags.Gamepad));
            try
            {
                var displays = SDL.GetDisplays(out _) ?? throw new InvalidOperationException(SDL.GetError());
                var primary = SDL.GetPrimaryDisplay();
                for (var index = 0; index < displays.Length; index++)
                {
                    GpuDevice.Check(SDL.GetDisplayBounds(displays[index], out var bounds));
                    Console.WriteLine($"[DISPLAY] {index + 1}: {SDL.GetDisplayName(displays[index])}, {bounds.W}x{bounds.H} at {bounds.X},{bounds.Y}{(displays[index] == primary ? " (primary)" : "")}");
                }
                if (args.Contains("--list-displays")) return 0;
                var dayCycleSmoke = args.Contains("--day-cycle-smoke-test");
                var highwaySmoke = dayCycleSmoke || args.Contains("--highway-smoke-test");
                var menuSmoke = args.Contains("--smoke-test") && !highwaySmoke;
                var smoke = highwaySmoke || menuSmoke;
                var seed = GeneratedHighway.DefaultSeed;
                if (args.FirstOrDefault(arg => arg.StartsWith("--seed=", StringComparison.Ordinal)) is { } seedArgument
                    && !int.TryParse(seedArgument.AsSpan(7), out seed))
                    throw new ArgumentException("--seed must be a signed 32-bit integer.");
                var selectedDisplay = smoke ? displays.FirstOrDefault(display => display != primary, primary) : primary;
                if (args.FirstOrDefault(arg => arg.StartsWith("--display=")) is { } displayArgument)
                {
                    if (!int.TryParse(displayArgument[10..], out var number) || number < 1 || number > displays.Length)
                        throw new ArgumentException($"--display must be between 1 and {displays.Length}.");
                    selectedDisplay = displays[number - 1];
                }
                var assets = new DirectoryAssetSource(Path.Combine(AppContext.BaseDirectory, "Content"));
                var settings = assets.ReadJsonAsync<RendererSettings>("graphics-settings.json").GetAwaiter().GetResult(); settings.Validate();
                var gameplay = assets.ReadJsonAsync<GameplaySettings>("gameplay-settings.json").GetAwaiter().GetResult(); gameplay.Validate();
                if (dayCycleSmoke) gameplay = gameplay with { DayCycle = new() { EveningSeconds = 1, DuskSeconds = 1 } };
                var sound = assets.ReadJsonAsync<SoundSettings>("audio-settings.json").GetAwaiter().GetResult(); sound.Validate();
                var configDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RaceImperialis");
                var preferences = new GraphicsPreferences(settings, Path.Combine(configDirectory, "graphics.json"));
                var audioPreferences = new AudioPreferences(sound, Path.Combine(configDirectory, "audio.json"));
                if (!smoke)
                {
                    preferences.LoadAsync().GetAwaiter().GetResult();
                    audioPreferences.LoadAsync().GetAwaiter().GetResult();
                }
                var window = GpuDevice.Require(SDL.CreateWindow("Race Imperialis — Capital Highway", 1280, 720,
                    SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity | SDL.WindowFlags.Hidden |
                    (smoke ? SDL.WindowFlags.NotFocusable : 0)));
                try
                {
                    var isWayland = string.Equals(SDL.GetCurrentVideoDriver(), "wayland", StringComparison.OrdinalIgnoreCase);
                    if (!isWayland)
                    {
                        var centered = unchecked((int)SDL.WindowPosCenteredDisplay((int)selectedDisplay));
                        GpuDevice.Check(SDL.SetWindowPosition(window, centered, centered));
                    }
                    GpuDevice.Check(SDL.ShowWindow(window));
                    GpuDevice.Check(SDL.SyncWindow(window));
                    var actualDisplay = SDL.GetDisplayForWindow(window);
                    if (!isWayland && actualDisplay != selectedDisplay)
                        throw new InvalidOperationException("The window manager did not place the game on the selected display.");
                    if (actualDisplay != 0)
                        selectedDisplay = actualDisplay;
                    Console.WriteLine($"[DISPLAY] Running on display {Array.IndexOf(displays, selectedDisplay) + 1}: {SDL.GetDisplayName(selectedDisplay)}");
                    using var gpu = new GpuDevice(window, args.Contains("--gpu-debug"), args.FirstOrDefault(a => a.StartsWith("--gpu="))?[6..]);
                    using var renderer = new SdlSceneRenderer(gpu, assets, settings);
                    using var ui = new SdlUiRenderer(assets);
                    var input = new SdlInput(window, useRelativeMouse: !smoke);
                    var highwayDriver = smoke ? new HighwaySmokeDriver(input) : null;
                    using var game = new Wolf(assets, settings, gameplay, audioPreferences, renderer, ui, input)
                    {
                        HighwaySeed = seed,
                        DrivingInput = highwayDriver
                    };
                    game.Load(preferences, initialScreen: highwaySmoke ? MenuScreen.None : MenuScreen.Main);
                    var highway = highwaySmoke ? game.Scene.Map : null;
                    var clock = Stopwatch.StartNew(); var previous = clock.Elapsed.TotalMilliseconds;
                    var quit = false; var frames = 0;
                    var startPosition = game.Scene.Player.Transform.Position;
                    var startingSection = game.Scene.Map.FirstSection;
                    var smokeArtifacts = Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "native-" + renderer.Driver);
                    var tunnelCaptured = false;
                    var tunnelExitCaptured = false;
                    var buildingCaptured = false;
                    var bridgeCaptured = false;
                    var mountainCaptured = false;
                    var bendCaptured = false;
                    var junctionCaptured = false;
                    var oncomingCaptured = false;
                    var outdoorPhases = new HashSet<HighwayDayPhase>();
                    var lastDayPhase = HighwayDayPhase.Evening;
                    var pausedPosition = Vector2.Zero;
                    GameScene? previousRun = null;
                    (Vector2 Origin, Vector2 Size) PresentationBounds()
                    {
                        SDL.GetWindowSize(window, out var logicalWidth, out var logicalHeight);
                        SDL.GetWindowSizeInPixels(window, out var width, out var height);
                        var bounds = renderer.GetPresentationBounds(width, height);
                        var toLogical = new Vector2((float)logicalWidth / Math.Max(1, width), (float)logicalHeight / Math.Max(1, height));
                        return (new Vector2(bounds.X, bounds.Y) * toLogical,
                            Vector2.Max(Vector2.One, new Vector2(bounds.W, bounds.H) * toLogical));
                    }

                    while (!quit)
                    {
                        var start = clock.Elapsed.TotalMilliseconds;
                        var elapsed = (float)(start - previous); previous = start;
                        var (origin, viewport) = PresentationBounds();
                        Vector2 Pointer(float x, float y) => new Vector2(x, y) - origin;
                        bool Inside(Vector2 point) => point.X >= 0 && point.Y >= 0 && point.X < viewport.X && point.Y < viewport.Y;
                        while (SDL.PollEvent(out var e))
                        {
                            if (e.Type is (uint)SDL.EventType.Quit or (uint)SDL.EventType.WindowCloseRequested) quit = true;
                            if (smoke) continue;
                            if (e.Type is (uint)SDL.EventType.WindowFocusLost or (uint)SDL.EventType.WindowMinimized)
                                game.OnWindowFocusLost();
                            if (e.Type == (uint)SDL.EventType.KeyDown)
                            {
                                if (!e.Key.Repeat)
                                {
                                    if (e.Key.Scancode == SDL.Scancode.Escape) game.HandleEscape();
                                    else if (e.Key.Scancode == SDL.Scancode.R && !game.MenuOpen) game.Restart();
                                }
                                if (!input.Captured)
                                {
                                    var shift = (e.Key.Mod & SDL.Keymod.Shift) != 0;
                                    if (e.Key.Scancode == SDL.Scancode.Up) game.Document.Input.MoveFocus(backwards: true);
                                    else if (e.Key.Scancode == SDL.Scancode.Down) game.Document.Input.MoveFocus(backwards: false);
                                    else
                                    {
                                        var key = e.Key.Scancode switch
                                        {
                                            SDL.Scancode.Tab => "Tab",
                                            SDL.Scancode.Return => "Enter",
                                            SDL.Scancode.Space => " ",
                                            SDL.Scancode.Left => "ArrowLeft",
                                            SDL.Scancode.Right => "ArrowRight",
                                            SDL.Scancode.Home => "Home",
                                            SDL.Scancode.End => "End",
                                            _ => ""
                                        };
                                        if (key.Length > 0) game.Document.Input.KeyDown(key, shift, e.Key.Repeat);
                                    }
                                }
                            }
                            if (!input.Captured && e.Type == (uint)SDL.EventType.MouseButtonDown)
                            {
                                var point = Pointer(e.Button.X, e.Button.Y);
                                if (Inside(point)) game.Document.Input.PointerDown(point);
                            }
                            if (!input.Captured && e.Type == (uint)SDL.EventType.MouseButtonUp) game.Document.Input.PointerUp(Pointer(e.Button.X, e.Button.Y));
                            if (!input.Captured && e.Type == (uint)SDL.EventType.MouseMotion) game.Document.Input.PointerMove(Pointer(e.Motion.X, e.Motion.Y));
                            if (!input.Captured && e.Type == (uint)SDL.EventType.MouseWheel)
                            {
                                var point = Pointer(e.Wheel.MouseX, e.Wheel.MouseY);
                                if (Inside(point)) game.Document.Input.Wheel(point, -e.Wheel.Y * 32);
                            }
                            input.Handle(e);
                        }
                        if (quit) break;
                        var captureTunnel = false;
                        var captureTunnelExit = false;
                        var captureBuilding = false;
                        var captureBridge = false;
                        var captureMountain = false;
                        var captureBend = false;
                        var captureJunction = false;
                        var captureOncoming = false;
                        var columnMode = settings.ColumnInterlaceFactor;
                        if (highway != null)
                        {
                            highwayDriver!.Update(game.Scene);
                            if (frames == 12) input.Keyboard.Press("KeyV");
                            if (frames == 18)
                                game.Scene.Player.Look.Update(0, new(-250, 180), game.Scene.Player.Settings);
                            if (!dayCycleSmoke && frames == 70) settings.ColumnInterlaceFactor = 2;
                            if (!dayCycleSmoke && frames == 240) settings.ColumnInterlaceFactor = 3;
                            var position = game.Scene.Player.Transform.Position;
                            var map = highway.RendererMap;
                            var y = (int)position.Y;
                            var covered = map.IsCellCovered((int)position.X, y);
                            var sectionRow = y % GeneratedHighway.SectionLength;
                            var currentSection = highway.FirstSection + y / GeneratedHighway.SectionLength;
                            var nextStyle = highway.TunnelStyleAt(currentSection + 1);
                            captureTunnel = !tunnelCaptured && covered && sectionRow >= 8;
                            captureTunnelExit = !tunnelExitCaptured && covered && sectionRow >= 32;
                            captureBuilding = !buildingCaptured && nextStyle == GeneratedHighway.TunnelStyle.Building &&
                                sectionRow >= GeneratedHighway.SectionLength - 20;
                            captureBridge = !bridgeCaptured && nextStyle == GeneratedHighway.TunnelStyle.Bridge &&
                                sectionRow >= GeneratedHighway.SectionLength - 14;
                            captureMountain = !mountainCaptured && nextStyle == GeneratedHighway.TunnelStyle.Mountain &&
                                sectionRow >= GeneratedHighway.SectionLength - 20;
                            captureBend = !bendCaptured && highway.DistanceAt(position) >= GeneratedHighway.SectionLength + 5;
                            var ahead = position.Y + 24;
                            captureJunction = !junctionCaptured && highway.RampAt(ahead) is { } ramp &&
                                MathF.Abs(ramp.Center - highway.RoadAt(ahead).Center) > 13;
                            captureOncoming = !oncomingCaptured && frames > 18 && game.Scene.Traffic!.Vehicles.Any(vehicle =>
                                vehicle.Driver.DirectionSign < 0 &&
                                vehicle.Car.Transform.Position.Y - position.Y is > 4 and < 9);
                            columnMode = settings.ColumnInterlaceFactor;
                            if (captureTunnel || captureTunnelExit || captureBuilding || captureBridge || captureMountain ||
                                captureBend || captureJunction || captureOncoming)
                                settings.ColumnInterlaceFactor = 1;
                            elapsed = dayCycleSmoke ? 1000f / 30 : 1000f / 60;
                        }
                        else if (menuSmoke)
                        {
                            if (frames == 2)
                            {
                                if (game.MenuScreen != MenuScreen.Main)
                                    throw new InvalidOperationException("Game did not launch to the main menu.");
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "main-menu.png"), ui.Bitmap, validateWorld: false);
                                game.StartFromMainMenu();
                            }
                            if (frames > 2 && frames < 480) highwayDriver!.Update(game.Scene);
                            if (frames == 350)
                            {
                                if (game.Scene.Map.DistanceAt(game.Scene.Player.Transform.Position) < 1)
                                    throw new InvalidOperationException("Starting from the main menu did not release highway driving.");
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "cockpit.png"), ui.Bitmap);
                                input.Keyboard.Press("KeyV");
                            }
                            if (frames == 390) renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "chase.png"), ui.Bitmap);
                            if (frames is 400 or 430 or 460)
                            {
                                var changed = GraphicsOptions.From(settings);
                                changed.ColumnInterlaceFactor = frames == 400 ? 2 : frames == 430 ? 3 : 1;
                                changed.Width = frames == 430 ? 800 : 960; changed.Height = frames == 430 ? 600 : 540;
                                renderer.ApplySettings(changed.ToRendererSettings(settings)); game.Scene.ApplyGraphicsSettings(settings);
                            }
                            if (frames == 480)
                            {
                                game.Pause();
                                pausedPosition = game.Scene.Player.Transform.Position;
                            }
                            if (frames == 490)
                            {
                                if (!game.Scene.Paused || game.Scene.Player.Transform.Position != pausedPosition)
                                    throw new InvalidOperationException("Pause menu did not stop highway driving.");
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "pause-menu.png"), ui.Bitmap);
                                game.OpenGraphicsMenu();
                            }
                            if (frames == 495)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "graphics.png"), ui.Bitmap);
                                game.OpenAudioMenu();
                            }
                            if (frames == 500)
                            {
                                if (!game.Scene.Paused || game.Scene.Player.Transform.Position != pausedPosition)
                                    throw new InvalidOperationException("Options submenu did not keep the highway paused.");
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "audio.png"), ui.Bitmap);
                                previousRun = game.Scene;
                                game.Restart();
                            }
                            elapsed = 1000f / 60;
                        }
                        game.Frame(elapsed, PresentationBounds().Size, preferences); frames++;
                        if (game.QuitRequested) quit = true;
                        if (highway != null)
                        {
                            if (frames == 12) renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-cockpit.png"), ui.Bitmap);
                            if (frames == 18)
                            {
                                if (game.Scene.CaptureFrame().Traffic.Count == 0)
                                    throw new InvalidOperationException("No traffic cars were available to render.");
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-chase.png"), ui.Bitmap);
                            }
                            if (frames == 19)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-elevated-chase.png"), ui.Bitmap);
                                game.Scene.Player.Look.Reset();
                            }
                            if (captureTunnel)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-tunnel.png"), ui.Bitmap);
                                tunnelCaptured = true;
                            }
                            if (captureTunnelExit)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-tunnel-exit.png"), ui.Bitmap);
                                tunnelExitCaptured = true;
                            }
                            if (captureBuilding)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-building.png"), ui.Bitmap);
                                buildingCaptured = true;
                            }
                            if (captureBridge)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-bridge.png"), ui.Bitmap);
                                bridgeCaptured = true;
                            }
                            if (captureMountain)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-mountain.png"), ui.Bitmap);
                                mountainCaptured = true;
                            }
                            if (captureBend)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-bend.png"), ui.Bitmap);
                                bendCaptured = true;
                            }
                            if (captureJunction)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-junction.png"), ui.Bitmap);
                                junctionCaptured = true;
                            }
                            if (captureOncoming)
                            {
                                renderer.SaveScreenshot(Path.Combine(smokeArtifacts, "highway-oncoming.png"), ui.Bitmap);
                                oncomingCaptured = true;
                            }
                            if (captureTunnel || captureTunnelExit || captureBuilding || captureBridge || captureMountain ||
                                captureBend || captureJunction || captureOncoming)
                                settings.ColumnInterlaceFactor = columnMode;
                            if (dayCycleSmoke)
                            {
                                var position = game.Scene.Player.Transform.Position;
                                var covered = highway.RendererMap.IsCellCovered((int)position.X, (int)position.Y);
                                var phase = highway.DayPhase;
                                var name = phase.ToString().ToLowerInvariant();
                                if (phase != lastDayPhase)
                                {
                                    if (!covered) throw new InvalidOperationException("The day cycle switched in open air.");
                                    renderer.SaveScreenshot(Path.Combine(smokeArtifacts, $"day-cycle-{name}-tunnel.png"), ui.Bitmap);
                                    Console.WriteLine($"[DAY CYCLE] Entered {name} at {highway.DistanceAt(position):F0} blocks, inside the tunnel.");
                                    lastDayPhase = phase;
                                }
                                if (!covered && !outdoorPhases.Contains(phase))
                                {
                                    var eye = game.Scene.CaptureFrame().Position;
                                    if (!highway.RendererMap.IsCellCovered((int)eye.X, (int)eye.Y) &&
                                        !highway.RendererMap.IsCellCovered((int)eye.X, (int)eye.Y - 8))
                                    {
                                        renderer.SaveScreenshot(Path.Combine(smokeArtifacts, $"day-cycle-{name}.png"), ui.Bitmap);
                                        outdoorPhases.Add(phase);
                                    }
                                }
                                if (outdoorPhases.Count == 3)
                                {
                                    Console.WriteLine($"PASS: SDL day cycle smoke test, {frames} frames, three skies and two hidden transitions; driver={renderer.Driver}");
                                    break;
                                }
                                if (frames >= 10800)
                                    throw new InvalidOperationException($"The day cycle smoke test stopped in {phase} at " +
                                        $"{highway.DistanceAt(position):F0} blocks and {game.Scene.Player.Controller.Speed:F1} blocks per second.");
                            }
                            else if (highway.Revision >= 5 && tunnelCaptured && tunnelExitCaptured && buildingCaptured &&
                                bridgeCaptured && mountainCaptured && junctionCaptured && oncomingCaptured)
                            {
                                Console.WriteLine($"PASS: SDL generated highway smoke test, {frames} frames, {highway.Revision - 1} window swaps, GPU readback; driver={renderer.Driver}");
                                break;
                            }
                            else if (frames >= 3600) throw new InvalidOperationException("The highway did not stream through the junction and districts.");
                        }
                        if (menuSmoke && frames == 501 &&
                            (ReferenceEquals(previousRun, game.Scene) || game.MenuOpen || game.Scene.Paused ||
                             game.Scene.Map.Seed != seed || game.Scene.Map.FirstSection != startingSection ||
                             Vector2.Distance(startPosition, game.Scene.Player.Transform.Position) > .02f))
                            throw new InvalidOperationException("Restart did not create a fresh drive with the same seed.");
                        if (menuSmoke && frames >= 520)
                        {
                            Console.WriteLine($"PASS: SDL native smoke test, {frames} frames, main menu, driving, camera, columns 1/2/3, resize, pause blur, graphics/audio options, same-seed restart, GPU readback; driver={renderer.Driver}"); break;
                        }
                        var delay = 1000.0 / settings.TargetFPS - (clock.Elapsed.TotalMilliseconds - start);
                        if (delay > 1) SDL.Delay((uint)delay);
                    }
                }
                finally { SDL.DestroyWindow(window); }
            }
            finally { SDL.Quit(); }
            return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
    }
}
