using System.Numerics;
using RaceImperialis.Audio;
using SkiaSharp;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.Input;
using WolfSlop.Engine.Sdl.Audio;
using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.Input;
using WolfSlop.Engine.Sdl.UI;
using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

/// <summary>Native game composition. All SDL calls run on the window thread.</summary>
public sealed class Wolf(DirectoryAssetSource assets, RendererSettings settings, GameplaySettings gameplay, AudioPreferences audioPreferences,
    SdlSceneRenderer renderer, SdlUiRenderer ui, SdlInput input) : IDisposable
{
    public int HighwaySeed { get; init; } = GeneratedHighway.DefaultSeed;
    internal IKeyboardInput? DrivingInput { get; init; }
    private GameScene? _scene;
    private ExampleHud? _hud;
    private NativeMenu? _menu;
    private MusicPlayer? _music;
    private SfxSystem? _sfx;
    private MusicDefinition? _soundtrack;
    internal ProfileStore Profile { get; init; } = new(null);
    private bool _timedRun;
    private bool _restart;
    private bool _needsFreshRun;
    private bool _pendingPauseBackdrop;
    private bool _forceWorldRenderForBackdrop;
    private const float WreckRevealSeconds = 3;
    private RunResult? _wreckReveal;
    private float _wreckSeconds;
    internal bool ShowingWreck => _wreckReveal != null;
    private float _fpsTime;
    private int _frames, _fps;

    public GameScene Scene => _scene ?? throw new InvalidOperationException("Load a highway run first.");
    public UiDocument Document => _hud!.Document;
    public MenuScreen MenuScreen => _menu?.Screen ?? MenuScreen.None;
    public bool MenuOpen => _menu?.IsOpen == true;
    public bool QuitRequested { get; private set; }

    public void Load(GraphicsPreferences preferences, MenuScreen initialScreen = MenuScreen.Main)
    {
        UnloadRun();
        var loader = new GameSceneLoader(assets, settings, gameplay);
        var (map, character) = loader.LoadHighwayAsync(HighwaySeed).GetAwaiter().GetResult();
        _soundtrack = map.Music;
        GraphicsOptions.LimitHighwayDistance(settings);
        renderer.PrepareSceneAsync(map.RendererMap, resources: new(character.AddTextures(map.RendererMap.Textures))
        {
            SkyTextures = HighwayDaylight.SkyTextures
        }).GetAwaiter().GetResult();
        _scene = new(map, character, DrivingInput ?? input, input, settings, gameplay);
        _scene.SetPaused(initialScreen != MenuScreen.None);
        _hud = new();
        _menu = new(
            Document,
            settings,
            preferences,
            audioPreferences,
            onStart: () => StartRun(true),
            onFreeDrive: () => StartRun(false),
            runDefinition: gameplay.Run,
            onContinue: ContinueRun,
            onRestart: Restart,
            onExitToMainMenu: ExitToMainMenu,
            onExitApp: () => QuitRequested = true,
            applyGraphics: ApplyGraphics,
            applyAudio: ApplyAudio,
            initialScreen: initialScreen);
        _menu.SetProfile(Profile);
        if (initialScreen == MenuScreen.None && _timedRun) BindRun();
        ApplyAudio(audioPreferences.Current);
        _fpsTime = 0;
        _frames = 0;
        _fps = 0;
        _restart = false;
        _needsFreshRun = false;
        _pendingPauseBackdrop = initialScreen == MenuScreen.Pause;
        _forceWorldRenderForBackdrop = initialScreen == MenuScreen.Pause;
        if (initialScreen == MenuScreen.None) input.Capture();
    }

    public void StartFromMainMenu()
    {
        if (_menu == null) return;
        _menu.Close();
        StartRun(true);
    }

    public void Pause()
    {
        if (_menu == null || _menu.IsOpen || ShowingWreck) return;
        input.Release();
        _pendingPauseBackdrop = true;
        _forceWorldRenderForBackdrop = false;
        _menu.ShowPauseMenu();
    }

    public void OpenGraphicsMenu()
    {
        if (_menu == null) return;
        if (!_menu.IsOpen) Pause();
        _menu.OpenGraphics();
    }

    public void OpenAudioMenu()
    {
        if (_menu == null) return;
        if (!_menu.IsOpen) Pause();
        _menu.OpenAudio();
    }

    public void HandleEscape()
    {
        if (_menu == null) return;
        if (_menu.Screen == MenuScreen.None) Pause();
        else _menu.HandleEscape();
    }

    public void OnWindowFocusLost()
    {
        if (_menu != null && !_menu.IsOpen && !ShowingWreck) Pause();
        else input.Release();
    }

    public void Restart()
    {
        if (ShowingWreck) return;
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        _restart = true;
    }

    public void Frame(float milliseconds, Vector2 viewport, GraphicsPreferences preferences)
    {
        if (_restart) Load(preferences, MenuScreen.None);
        if (_wreckReveal is { } wreck)
        {
            var seconds = Math.Clamp(milliseconds / 1000f, 0, .25f);
            _wreckSeconds += seconds;
            if (_wreckSeconds >= WreckRevealSeconds)
            {
                _wreckReveal = null;
                ShowResults(wreck);
            }
            else Scene.UpdateWreckCamera(seconds);
        }
        var wasPaused = Scene.Paused;
        Scene.SetPaused(MenuOpen || ShowingWreck);
        var highway = Scene.Map;
        var firstSection = highway.FirstSection;
        Scene.Update(wasPaused != Scene.Paused ? 0 : Math.Min(100, milliseconds));
        if (highway.FirstSection != firstSection)
            _sfx?.TranslateShots(new(0, (firstSection - highway.FirstSection) * GeneratedHighway.SectionLength));
        _music?.SetPlaying(!Scene.Paused);
        _music?.Update();
        var frame = Scene.CaptureFrame();
        _sfx?.Update(Scene.CaptureAudioFrame(frame, !Scene.Paused || ShowingWreck, milliseconds / 1000));
        renderer.Render(frame);
        _frames++;
        _fpsTime += milliseconds;
        if (_fpsTime >= 500) { _fps = (int)MathF.Round(_frames * 1000 / _fpsTime); _fpsTime = 0; _frames = 0; }
        _menu!.UpdateViewport(viewport);
        if (_pendingPauseBackdrop && _menu.IsPauseFlow)
        {
            _pendingPauseBackdrop = false;
            CapturePauseBackdrop(frame, viewport, _forceWorldRenderForBackdrop);
            _forceWorldRenderForBackdrop = false;
        }
        _menu.UpdateHint(ShowingWreck ? double.PositiveInfinity : Scene.DrivingSeconds,
            Scene.Run != null && frame.FirstPerson.Kind == FirstPersonViewKind.Cockpit);
        _hud!.Update(Scene, frame, viewport, _fps, showGameplayHud: !MenuOpen);
        ui.Render(Document.BuildFrame(viewport, ui));
        renderer.Present(ui.Bitmap, renderWorld: !MenuOpen);
    }

    private void StartRun(bool timed)
    {
        _timedRun = timed;
        if (_needsFreshRun) Restart();
        else
        {
            if (timed) BindRun();
            ContinueRun();
        }
    }

    private void BindRun()
    {
        var run = Scene.BeginRun();
        _hud!.BindRun(run);
        _menu!.BindRun(run);
        run.RunEnded += result =>
        {
            Profile.Bank(result);
            Scene.SetPaused(true);
            if (result.Outcome == RunOutcome.Wrecked)
            {
                _wreckReveal = result;
                _wreckSeconds = 0;
            }
            else ShowResults(result);
        };
    }

    private void ShowResults(RunResult result)
    {
        input.Release();
        _pendingPauseBackdrop = true;
        _forceWorldRenderForBackdrop = true;
        _menu!.ShowResults(result, Profile);
    }

    private void ContinueRun()
    {
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        input.Capture();
    }

    private void ExitToMainMenu()
    {
        input.Release();
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        _pendingPauseBackdrop = false;
        _forceWorldRenderForBackdrop = false;
        _needsFreshRun = true;
    }

    private void ApplyGraphics(RendererSettings next)
    {
        renderer.ApplySettings(next);
        Scene.ApplyGraphicsSettings(settings);
        if (_menu?.IsPauseFlow == true)
        {
            _pendingPauseBackdrop = true;
            _forceWorldRenderForBackdrop = true;
        }
    }

    private void CreateSfx(SoundSettings sound)
    {
        var effects = new SdlSfxBackend<SfxCue>(assets, sound.Sfx.Clips, new SfxVariantSelector().Select, (cue, path) =>
        {
            if (cue is not (SfxCue.MudSlow or SfxCue.MudMid or SfxCue.MudHigh)) return 1;
            using var wave = assets.Open(path);
            return SfxClipLevels.MudGain(wave);
        });
        _sfx = new(effects, sound);
    }

    private void ApplyAudio(SoundSettings sound)
    {
        try
        {
            if (_soundtrack is { Tracks.Length: > 0 } music)
            {
                _music ??= new(new SdlAudioBackend(assets), music, sound);
                _music.SetVolume(sound.GetMusicVolume(music));
            }
            var sfxVolume = sound.Volume * sound.Sfx.Volume;
            if (_sfx == null && sfxVolume > 0) CreateSfx(sound);
            else _sfx?.SetVolume(sfxVolume);
        }
        catch (Exception ex) { Console.Error.WriteLine($"[AUDIO] {ex.Message}"); }
    }

    private void CapturePauseBackdrop(ExampleRenderFrame frame, Vector2 viewport, bool forceWorldRender)
    {
        _menu!.SetCapturingBackdrop(true);
        try
        {
            _hud!.Update(Scene, frame, viewport, _fps, showGameplayHud: true);
            ui.Render(Document.BuildFrame(viewport, ui));
            using var world = renderer.CaptureWorldBitmap(forceWorldRender);
            var sourceUi = ui.Bitmap;
            var targetWidth = Math.Max(1, sourceUi.Width / 2);
            var targetHeight = Math.Max(1, sourceUi.Height / 2);
            using var combined = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(combined))
            {
                canvas.Clear(SKColors.Black);
                var dst = new SKRect(0, 0, targetWidth, targetHeight);
                using var paint = new SKPaint { IsAntialias = true };
                canvas.DrawBitmap(world, dst, paint);
                canvas.DrawBitmap(sourceUi, dst, paint);
            }
            var blurred = new SKBitmap(new SKImageInfo(targetWidth, targetHeight, SKColorType.Rgba8888, SKAlphaType.Premul));
            using (var canvas = new SKCanvas(blurred))
            {
                canvas.Clear(SKColors.Black);
                var sigma = Math.Clamp(targetHeight / 34f, 6f, 16f);
                using var filter = SKImageFilter.CreateBlur(sigma, sigma, SKShaderTileMode.Clamp);
                using var paint = new SKPaint { ImageFilter = filter };
                canvas.DrawBitmap(combined, 0, 0, paint);
            }
            ui.SetDynamicImage(NativeMenu.PauseBackdropSource, blurred);
        }
        finally
        {
            _menu.SetCapturingBackdrop(false);
        }
    }

    private void UnloadRun()
    {
        _wreckReveal = null;
        input.Release();
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        _music?.Dispose();
        _sfx?.Dispose();
        _hud?.Dispose();
        _scene?.Dispose();
        _music = null;
        _sfx = null;
        _soundtrack = null;
        _menu = null;
        _hud = null;
        _scene = null;
    }

    public void Dispose() => UnloadRun();
}
