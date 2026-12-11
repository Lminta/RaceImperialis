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
    public const string DefaultMapPath = "maps/pine-loop.json";
    public bool UsePineLoop { get; init; }
    public int HighwaySeed { get; init; } = GeneratedHighway.DefaultSeed;
    internal IKeyboardInput? DrivingInput { get; init; }
    private GameScene? _scene;
    private ExampleHud? _hud;
    private NativeMenu? _menu;
    private MusicPlayer? _music;
    private SfxSystem? _sfx;
    private MusicDefinition? _soundtrack;
    private Vector2[] _crowds = [];
    private Vector2 _countdownPosition;
    private RaceDifficulty? _restart;
    private MenuScreen _restartScreen = MenuScreen.None;
    private bool _needsFreshRun;
    private bool _pendingPauseBackdrop;
    private bool _forceWorldRenderForBackdrop;
    private float _fpsTime;
    private int _frames, _fps;

    public GameScene Scene => _scene ?? throw new InvalidOperationException("Load a race first.");
    public UiDocument Document => _hud!.Document;
    public RaceDifficulty Difficulty { get; private set; } = gameplay.Opponents.DefaultDifficulty;
    public MenuScreen MenuScreen => _menu?.Screen ?? MenuScreen.None;
    public bool MenuOpen => _menu?.IsOpen == true;
    public bool QuitRequested { get; private set; }

    public void Load(GraphicsPreferences preferences, RaceDifficulty? difficulty = null, MenuScreen initialScreen = MenuScreen.Main)
    {
        input.Release();
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        _music?.Dispose(); _music = null;
        _sfx?.Dispose(); _sfx = null;
        _hud?.Dispose();
        _scene?.Dispose();
        Difficulty = difficulty ?? Difficulty;
        var loader = new GameSceneLoader(assets, settings, gameplay);
        IMap map;
        ICharacterAppearance character;
        if (UsePineLoop)
        {
            var loaded = loader.LoadAsync(DefaultMapPath).GetAwaiter().GetResult();
            (map, character, _soundtrack) = (loaded.Map, loaded.Character, loaded.Map.Music);
        }
        else
        {
            var loaded = loader.LoadHighwayAsync(HighwaySeed).GetAwaiter().GetResult();
            (map, character, _soundtrack) = (loaded.Map, loaded.Character, loaded.Map.Music);
            if (settings.RenderDistance > GeneratedHighway.MaxRenderDistance)
            {
                settings.RenderDistance = GeneratedHighway.MaxRenderDistance;
                settings.FogStartDistance = Math.Min(settings.FogStartDistance, settings.RenderDistance - 1);
            }
        }
        renderer.PrepareSceneAsync(map.RendererMap, resources: new(character.AddTextures(map.RendererMap.Textures))).GetAwaiter().GetResult();
        _scene = new(map, character, DrivingInput ?? input, input, settings, gameplay, Difficulty);
        _scene.SetPaused(initialScreen != MenuScreen.None);
        _crowds = map.AmbientEmitters.Where(e => e.Cue == "crowd").Select(e => e.Position).ToArray();
        var gate = map.RendererMap.GetRace()?.StartFinish.Center;
        _countdownPosition = gate == null ? new(map.Spawn.X, map.Spawn.Y) : new(gate[0], gate[1]);
        _hud = new(true, map.RendererMap.GetRaceMinimap(), map is GeneratedHighway);
        _hud.RestartRequested += Restart;
        _menu = new(
            Document,
            settings,
            preferences,
            audioPreferences,
            onStart: StartRun,
            onContinue: ContinueRun,
            onRestart: Restart,
            onExitToMainMenu: ExitToMainMenu,
            onExitApp: () => QuitRequested = true,
            applyGraphics: ApplyGraphics,
            applyAudio: ApplyAudio,
            initialScreen: initialScreen);
        InitializeAudio(audioPreferences.Current);
        _fpsTime = 0;
        _frames = 0;
        _restart = null;
        _needsFreshRun = false;
        _pendingPauseBackdrop = initialScreen == MenuScreen.Pause;
        _forceWorldRenderForBackdrop = initialScreen == MenuScreen.Pause;
        if (initialScreen == MenuScreen.None) input.Capture();
    }

    public void StartFromMainMenu()
    {
        if (_menu == null) return;
        _menu.Close();
        StartRun();
    }

    public void Pause()
    {
        if (_menu == null || _menu.IsOpen) return;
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
        input.Release();
        if (_menu != null && !_menu.IsOpen) Pause();
    }

    public void Restart()
    {
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        _restartScreen = MenuScreen.None;
        _restart = Difficulty;
    }

    public void Frame(float milliseconds, Vector2 viewport, GraphicsPreferences preferences)
    {
        if (_restart is { } next) Load(preferences, next, _restartScreen);
        var wasPaused = Scene.Paused;
        Scene.SetPaused(MenuOpen);
        var highway = Scene.Map as GeneratedHighway;
        var firstSection = highway?.FirstSection ?? 0;
        Scene.Update(wasPaused != Scene.Paused ? 0 : Math.Min(100, milliseconds));
        if (highway != null && highway.FirstSection != firstSection)
            _sfx?.TranslateShots(new(0, (firstSection - highway.FirstSection) * GeneratedHighway.SectionLength));
        var sound = audioPreferences.Current;
        var race = Scene.PlayerRaceState;
        var volume = race is { Phase: RacePhase.Countdown } countdown ? sound.CountdownVolumeScale(countdown.CountdownProgress) : 1;
        _music?.SetPlaying(!Scene.Paused && (highway != null || race?.Phase is RacePhase.Countdown or RacePhase.Racing), volume);
        _music?.Update();
        if (race is { Phase: RacePhase.Finished } && input.Captured) input.Release();
        var frame = Scene.CaptureFrame();
        _sfx?.Update(Scene.CaptureAudioFrame(frame, !Scene.Paused, milliseconds / 1000));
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
        _hud!.Update(Scene, frame, viewport, _fps, milliseconds, showGameplayHud: !_menu.IsMainMenuFlow);
        ui.Render(Document.BuildFrame(viewport, ui));
        renderer.Present(ui.Bitmap, renderWorld: !MenuOpen);
    }

    private void StartRun()
    {
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        if (_needsFreshRun)
        {
            _restartScreen = MenuScreen.None;
            _restart = Difficulty;
            return;
        }
        input.Capture();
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

    private void InitializeAudio(SoundSettings sound)
    {
        try
        {
            if (_soundtrack is { Tracks.Length: > 0 } music)
                _music = new(new SdlAudioBackend(assets), music, sound);
            if (sound.Volume > 0 && sound.Sfx.Volume > 0)
                CreateSfx(sound);
        }
        catch (Exception ex) { Console.Error.WriteLine($"[AUDIO] {ex.Message}"); }
    }

    private void CreateSfx(SoundSettings sound)
    {
        var effects = new SdlSfxBackend<SfxCue>(assets, sound.Sfx.Clips, new SfxVariantSelector().Select, (cue, path) =>
        {
            if (cue is not (SfxCue.MudSlow or SfxCue.MudMid or SfxCue.MudHigh)) return 1;
            using var wave = assets.Open(path);
            return SfxClipLevels.MudGain(wave);
        });
        _sfx = new(effects, sound, _crowds, _countdownPosition);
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
            _hud!.Update(Scene, frame, viewport, _fps, 0, showGameplayHud: true);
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

    public void Dispose()
    {
        input.Release();
        ui.SetDynamicImage(NativeMenu.PauseBackdropSource, null);
        _music?.Dispose();
        _sfx?.Dispose();
        _hud?.Dispose();
        _scene?.Dispose();
    }
}
