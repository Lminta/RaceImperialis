using System.Numerics;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.Input;
using WolfSlop.Engine.Sdl.UI;

internal sealed class MenuSmokeTest(SdlSceneRenderer renderer, SdlUiRenderer ui, SdlInput input, HighwaySmokeDriver driver,
    RendererSettings settings, GameScene startingRun) : NativeSmokeTest(renderer, ui)
{
    private const int RestartFrame = 500;
    private const int FrameCount = 520;
    private const int HornFrame = 60;
    private readonly Vector2 _start = startingRun.PlayerPose.Position;
    private readonly long _startingSection = startingRun.Map.FirstSection;
    private readonly int _seed = startingRun.Map.Seed;
    private Vector2 _pausedPosition;
    private GameScene? _previousRun;

    public override void BeforeFrame(Wolf game, int frames)
    {
        if (frames is > 2 and < 480) driver.Update(game.Scene);
        switch (frames)
        {
            case 2:
                if (game.MenuScreen != MenuScreen.Main)
                    throw new InvalidOperationException("Game did not launch to the main menu.");
                Capture("main-menu", validateWorld: false);
                game.StartFromMainMenu();
                break;
            case HornFrame:
                input.Keyboard.Press("KeyF");
                input.Keyboard.Release("KeyF");
                break;
            case 350:
                if (game.Scene.Map.DistanceAt(game.Scene.PlayerPose.Position) < 1)
                    throw new InvalidOperationException("Starting from the main menu did not release highway driving.");
                Capture("cockpit");
                input.Keyboard.Press("KeyV");
                break;
            case 390:
                Capture("chase");
                break;
            case 400:
                ChangeGraphics(game.Scene, 960, 540, 2);
                break;
            case 430:
                ChangeGraphics(game.Scene, 800, 600, 3);
                break;
            case 460:
                ChangeGraphics(game.Scene, 960, 540, 1);
                break;
            case 480:
                _pausedPosition = game.Scene.PlayerPose.Position;
                game.Pause();
                break;
            case 490:
                AssertPaused(game.Scene);
                Capture("pause-menu");
                game.OpenGraphicsMenu();
                break;
            case 495:
                Capture("graphics");
                game.OpenAudioMenu();
                break;
            case RestartFrame:
                AssertPaused(game.Scene);
                Capture("audio");
                _previousRun = game.Scene;
                game.Restart();
                break;
        }
    }

    public override bool AfterFrame(Wolf game, int frames)
    {
        if (frames == HornFrame + 1)
        {
            var driving = game.Scene.CaptureFrame();
            if (game.Scene.CaptureAudioFrame(driving, true, FrameMilliseconds / 1000).HornPosition == null ||
                driving.DynamicLights.Count(light => light is { Kind: LightKind.Spot, CastShadows: true, Range: > 28 }) != 2)
                throw new InvalidOperationException("F did not sound the horn and flash both high beams.");
            Capture("horn-high-beams");
        }
        if (frames == RestartFrame + 1 &&
            (ReferenceEquals(_previousRun, game.Scene) || game.MenuOpen || game.Scene.Paused ||
             game.Scene.Map.Seed != _seed || game.Scene.Map.FirstSection != _startingSection ||
             Vector2.Distance(_start, game.Scene.PlayerPose.Position) > .02f))
            throw new InvalidOperationException("Restart did not create a fresh drive with the same seed.");
        if (frames < FrameCount) return false;

        Console.WriteLine($"PASS: SDL native smoke test, {frames} frames, main menu, driving, horn and high beams, camera, columns 1/2/3, resize, pause blur, graphics/audio options, same-seed restart, GPU readback (driver {Driver}).");
        return true;
    }

    private void AssertPaused(GameScene scene)
    {
        if (!scene.Paused || scene.PlayerPose.Position != _pausedPosition)
            throw new InvalidOperationException("The menu did not keep the highway paused.");
    }

    private void ChangeGraphics(GameScene scene, int width, int height, int columns)
    {
        var draft = GraphicsOptions.From(settings);
        draft.Width = width;
        draft.Height = height;
        draft.ColumnInterlaceFactor = columns;
        Renderer.ApplySettings(draft.ToRendererSettings(settings));
        scene.ApplyGraphicsSettings(settings);
    }
}
