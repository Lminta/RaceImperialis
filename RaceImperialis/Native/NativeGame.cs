using System.Diagnostics;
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
            try { return RunInitialized(args); }
            finally { SDL.Quit(); }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    private static int RunInitialized(string[] args)
    {
        var displays = SDL.GetDisplays(out _) ?? throw new InvalidOperationException(SDL.GetError());
        var primary = SDL.GetPrimaryDisplay();
        for (var index = 0; index < displays.Length; index++)
        {
            GpuDevice.Check(SDL.GetDisplayBounds(displays[index], out var bounds));
            var kind = displays[index] == primary ? " (primary)" : "";
            Console.WriteLine($"[DISPLAY] {index + 1}: {SDL.GetDisplayName(displays[index])}, {bounds.W}x{bounds.H} at {bounds.X},{bounds.Y}{kind}");
        }
        if (args.Contains("--list-displays")) return 0;

        var dayCycleSmoke = args.Contains("--day-cycle-smoke-test");
        var highwaySmoke = dayCycleSmoke || args.Contains("--highway-smoke-test");
        var gameplaySmoke = args.Contains("--gameplay-smoke-test");
        var smoke = gameplaySmoke || highwaySmoke || args.Contains("--smoke-test");
        var seed = GeneratedHighway.DefaultSeed;
        if (Option("--seed=") is { } seedOption && !int.TryParse(seedOption, out seed))
            throw new ArgumentException("--seed must be a signed 32-bit integer.");

        var selectedDisplay = smoke ? displays.FirstOrDefault(display => display != primary, primary) : primary;
        if (Option("--display=") is { } displayOption)
        {
            if (!int.TryParse(displayOption, out var number) || number < 1 || number > displays.Length)
                throw new ArgumentException($"--display must be between 1 and {displays.Length}.");
            selectedDisplay = displays[number - 1];
        }

        var assets = new DirectoryAssetSource(Path.Combine(AppContext.BaseDirectory, "Content"));
        var settings = assets.ReadJsonAsync<RendererSettings>("graphics-settings.json").GetAwaiter().GetResult();
        settings.Validate();
        var gameplay = assets.ReadJsonAsync<GameplaySettings>("gameplay-settings.json").GetAwaiter().GetResult();
        gameplay.Validate();
        if (dayCycleSmoke)
            gameplay = gameplay with { DayCycle = new() { DaySeconds = 1, EveningSeconds = 1, DuskSeconds = 1 } };
        if (gameplaySmoke)
            gameplay = gameplay with
            {
                Run = new() { DurationSeconds = 8 },
                Absolution = gameplay.Absolution with { DonationChance = 1 }
            };
        var sound = assets.ReadJsonAsync<SoundSettings>("audio-settings.json").GetAwaiter().GetResult();
        sound.Validate();
        var config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RaceImperialis");
        var profile = new ProfileStore(smoke ? null : Path.Combine(config, "profile.json"));
        profile.Load();
        var preferences = new GraphicsPreferences(settings, Path.Combine(config, "graphics.json"));
        var audioPreferences = new AudioPreferences(sound, Path.Combine(config, "audio.json"));
        if (!smoke)
        {
            preferences.LoadAsync().GetAwaiter().GetResult();
            audioPreferences.LoadAsync().GetAwaiter().GetResult();
        }

        const int windowWidth = 1280, windowHeight = 720;
        var flags = SDL.WindowFlags.Resizable | SDL.WindowFlags.HighPixelDensity | SDL.WindowFlags.Hidden;
        if (smoke) flags |= SDL.WindowFlags.NotFocusable;
        var window = GpuDevice.Require(SDL.CreateWindow("Race Imperialis — Capital Highway", windowWidth, windowHeight, flags));
        try
        {
            ShowWindow(window, displays, selectedDisplay);
            using var gpu = new GpuDevice(window, args.Contains("--gpu-debug"), Option("--gpu="));
            using var renderer = new SdlSceneRenderer(gpu, assets, settings);
            using var ui = new SdlUiRenderer(assets);
            var input = new SdlInput(window, useRelativeMouse: !smoke);
            var driver = smoke ? new HighwaySmokeDriver(input) : null;
            using var game = new Wolf(assets, settings, gameplay, audioPreferences, renderer, ui, input)
            {
                HighwaySeed = seed,
                Profile = profile,
                DrivingInput = driver
            };
            game.Load(preferences, initialScreen: highwaySmoke ? MenuScreen.None : MenuScreen.Main);
            NativeSmokeTest? scenario = driver == null ? null : highwaySmoke
                ? new HighwaySmokeTest(renderer, ui, input, driver, settings, dayCycleSmoke)
                : gameplaySmoke ? new GameplaySmokeTest(renderer, ui, driver)
                : new MenuSmokeTest(renderer, ui, input, driver, settings, game.Scene);
            return RunFrames(window, game, input, renderer, settings, preferences, scenario);
        }
        finally { SDL.DestroyWindow(window); }

        string? Option(string prefix) => args.FirstOrDefault(arg => arg.StartsWith(prefix, StringComparison.Ordinal))?[prefix.Length..];
    }

    private static void ShowWindow(nint window, uint[] displays, uint selectedDisplay)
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
        if (actualDisplay != 0) selectedDisplay = actualDisplay;
        Console.WriteLine($"[DISPLAY] Running on display {Array.IndexOf(displays, selectedDisplay) + 1}: {SDL.GetDisplayName(selectedDisplay)}");
    }

    private static int RunFrames(nint window, Wolf game, SdlInput input, SdlSceneRenderer renderer, RendererSettings settings,
        GraphicsPreferences preferences, NativeSmokeTest? scenario)
    {
        var clock = Stopwatch.StartNew();
        var previous = clock.Elapsed.TotalMilliseconds;
        var frames = 0;
        while (!game.QuitRequested)
        {
            var start = clock.Elapsed.TotalMilliseconds;
            var elapsed = (float)(start - previous);
            previous = start;
            if (!NativeInput.Poll(game, input, PresentationArea.Read(window, renderer), syntheticDriving: scenario != null))
                break;

            scenario?.BeforeFrame(game, frames);
            game.Frame(scenario?.FrameMilliseconds ?? elapsed, PresentationArea.Read(window, renderer).Size, preferences);
            frames++;
            if (scenario?.AfterFrame(game, frames) == true) return 0;

            var delay = settings.TargetFrameInterval - (clock.Elapsed.TotalMilliseconds - start);
            if (delay > 1) SDL.Delay((uint)delay);
        }

        if (scenario == null) return 0;
        Console.Error.WriteLine("The window closed before the smoke test finished.");
        return 1;
    }
}
