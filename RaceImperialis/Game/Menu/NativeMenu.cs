using System.Numerics;
using RaceImperialis.Audio;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.UI;
using static RaceImperialis.Game.MenuControls;

namespace RaceImperialis.Game;

public enum MenuScreen
{
    None,
    Main,
    Pause,
    Options,
    Graphics,
    Audio
}

public sealed class NativeMenu
{
    public const string MainBackgroundSource = "textures/ui/main-menu-background.jpg";
    public const string PauseBackdropSource = "dynamic://pause-backdrop";

    private readonly UiDocument _document;
    private readonly Action _onStart;
    private readonly Action _onContinue;
    private readonly Action _onRestart;
    private readonly Action _onExitToMainMenu;
    private readonly Action _onExitApp;
    private readonly UiText _controlsHint;
    private readonly UiPanel _overlay, _scrim;
    private readonly UiImage _mainBackground, _pauseBackground;
    private readonly UiPanel _mainPanel, _pausePanel, _optionsPanel;
    private readonly GraphicsMenu _graphics;
    private readonly AudioMenu _audio;
    private MenuScreen _returnTo = MenuScreen.Main;
    private Vector2 _lastViewport;

    public MenuScreen Screen { get; private set; }
    public bool IsOpen => Screen != MenuScreen.None;
    public bool IsMainMenuFlow => Screen != MenuScreen.None && _returnTo == MenuScreen.Main;
    public bool IsPauseFlow => Screen != MenuScreen.None && _returnTo == MenuScreen.Pause;

    public NativeMenu(
        UiDocument document,
        RendererSettings settings,
        GraphicsPreferences graphicsPreferences,
        AudioPreferences audioPreferences,
        Action onStart,
        Action onContinue,
        Action onRestart,
        Action onExitToMainMenu,
        Action onExitApp,
        Action<RendererSettings> applyGraphics,
        Action<SoundSettings> applyAudio,
        MenuScreen initialScreen = MenuScreen.Main)
    {
        _document = document;
        _onStart = onStart;
        _onContinue = onContinue;
        _onRestart = onRestart;
        _onExitToMainMenu = onExitToMainMenu;
        _onExitApp = onExitApp;

        _controlsHint = document.Root.Add(new UiText("driving-controls")
        {
            Text = "W accelerate · S reverse · A/D steer · Space brake\nF horn / high beams · V camera · Mouse look · Esc menu",
            Font = new(Size: 12),
            Style = new()
            {
                Anchor = new(1, 1), Pivot = new(1, 1), Position = new(-12, -12),
                Padding = new(8, 6), Background = "#0b111acc", CornerRadius = 4, ZIndex = 10
            }
        });

        _overlay = document.Root.Add(new UiPanel("menu-overlay")
        {
            Visible = false, BlocksInput = true,
            Style = UiStyle.Fill with { ZIndex = 200 }
        });
        _mainBackground = _overlay.Add(new UiImage("menu-main-bg")
        {
            Source = MainBackgroundSource, Fit = UiImageFit.Cover, Visible = false,
            Style = UiStyle.Fill
        });
        _pauseBackground = _overlay.Add(new UiImage("menu-pause-bg")
        {
            Source = PauseBackdropSource, Fit = UiImageFit.Stretch, Visible = false,
            Style = UiStyle.Fill
        });
        _scrim = _overlay.Add(new UiPanel("menu-scrim")
        {
            Style = UiStyle.Fill with { Background = "#070c1459" }
        });

        // Main menu
        _mainPanel = _overlay.Add(Card("menu-main", 340, leftAnchored: true));
        _mainPanel.Add(Heading("menu-title", "RACE IMPERIALIS", 28));
        MenuButton(_mainPanel, "menu-start", "Start", () => { Close(); _onStart(); });
        MenuButton(_mainPanel, "menu-options", "Options", () => OpenOptions(MenuScreen.Main));
        MenuButton(_mainPanel, "menu-exit", "Exit", () => _onExitApp());

        // In-game pause menu
        _pausePanel = _overlay.Add(Card("menu-pause", 340));
        _pausePanel.Add(Heading("pause-title", "Paused", 26));
        MenuButton(_pausePanel, "pause-continue", "Continue", () => { Close(); _onContinue(); });
        MenuButton(_pausePanel, "pause-restart", "Restart", () => { Close(); _onRestart(); });
        MenuButton(_pausePanel, "pause-options", "Options", () => OpenOptions(MenuScreen.Pause));
        MenuButton(_pausePanel, "pause-exit", "Exit", () => { ShowMainMenu(); _onExitToMainMenu(); });

        // Options hub
        _optionsPanel = _overlay.Add(Card("menu-options-panel", 380));
        _optionsPanel.Add(Heading("options-title", "Options", 26));
        MenuButton(_optionsPanel, "options-graphics", "Graphics", OpenGraphics);
        MenuButton(_optionsPanel, "options-audio", "Music & Sound", OpenAudio);
        MenuButton(_optionsPanel, "options-back", "Back", () => Show(_returnTo));

        _graphics = new(settings, graphicsPreferences, applyGraphics, () => Show(MenuScreen.Options));
        _audio = new(audioPreferences, applyAudio, () => Show(MenuScreen.Options));
        _overlay.Add(_graphics.Panel);
        _overlay.Add(_audio.Panel);

        if (initialScreen == MenuScreen.Main) ShowMainMenu();
        else if (initialScreen == MenuScreen.Pause) ShowPauseMenu();
        else Close();
    }

    public void ShowMainMenu()
    {
        _returnTo = MenuScreen.Main;
        Show(MenuScreen.Main);
    }

    public void ShowPauseMenu()
    {
        _returnTo = MenuScreen.Pause;
        Show(MenuScreen.Pause);
    }

    public void OpenOptions(MenuScreen returnTo)
    {
        _returnTo = returnTo == MenuScreen.Pause ? MenuScreen.Pause : MenuScreen.Main;
        Show(MenuScreen.Options);
    }

    public void OpenGraphics()
    {
        _graphics.Open();
        Show(MenuScreen.Graphics);
    }

    public void OpenAudio()
    {
        _audio.Open();
        Show(MenuScreen.Audio);
    }

    public void Close()
    {
        Screen = MenuScreen.None;
        _overlay.Visible = false;
        _mainPanel.Visible = false;
        _pausePanel.Visible = false;
        _optionsPanel.Visible = false;
        _graphics.Panel.Visible = false;
        _audio.Panel.Visible = false;
        _mainBackground.Visible = false;
        _pauseBackground.Visible = false;
        _controlsHint.Visible = true;
        _document.ModalRoot = null;
    }

    public void HandleEscape()
    {
        switch (Screen)
        {
            case MenuScreen.None:
                ShowPauseMenu();
                break;
            case MenuScreen.Pause:
                Close();
                _onContinue();
                break;
            case MenuScreen.Options:
                Show(_returnTo);
                break;
            case MenuScreen.Graphics:
                Show(MenuScreen.Options);
                break;
            case MenuScreen.Audio:
                _audio.Cancel();
                break;
            case MenuScreen.Main:
                break;
        }
    }

    public void UpdateViewport(Vector2 viewport)
    {
        if (viewport == _lastViewport) return;
        _lastViewport = viewport;
        _mainPanel.Style = _mainPanel.Style with
        {
            Width = MathF.Min(340, MathF.Max(240, viewport.X - 48)),
            Anchor = viewport.X < 680 ? new(.5f) : new(.07f, .5f),
            Pivot = viewport.X < 680 ? new(.5f) : new(0, .5f)
        };
        _pausePanel.Style = _pausePanel.Style with { Width = MathF.Min(340, MathF.Max(240, viewport.X - 32)) };
        _optionsPanel.Style = _optionsPanel.Style with { Width = MathF.Min(380, MathF.Max(260, viewport.X - 32)) };
        _graphics.Resize(viewport);
        _audio.Resize(viewport);
    }

    internal void SetCapturingBackdrop(bool capturing)
    {
        if (capturing)
        {
            _overlay.Visible = false;
            _controlsHint.Visible = false;
        }
        else
        {
            _overlay.Visible = Screen != MenuScreen.None;
            _controlsHint.Visible = Screen == MenuScreen.None;
        }
    }

    private void Show(MenuScreen screen)
    {
        if (screen == MenuScreen.None) { Close(); return; }
        Screen = screen;
        _overlay.Visible = true;
        _controlsHint.Visible = false;
        var mainFlow = _returnTo == MenuScreen.Main;
        _mainBackground.Visible = mainFlow;
        _pauseBackground.Visible = !mainFlow;
        _scrim.Style = _scrim.Style with { Background = mainFlow && screen == MenuScreen.Main ? "#070c1438" : "#070c1480" };
        _mainPanel.Visible = screen == MenuScreen.Main;
        _pausePanel.Visible = screen == MenuScreen.Pause;
        _optionsPanel.Visible = screen == MenuScreen.Options;
        _graphics.Panel.Visible = screen == MenuScreen.Graphics;
        _audio.Panel.Visible = screen == MenuScreen.Audio;
        var active = screen switch
        {
            MenuScreen.Main => _mainPanel,
            MenuScreen.Pause => _pausePanel,
            MenuScreen.Options => _optionsPanel,
            MenuScreen.Graphics => _graphics.Panel,
            MenuScreen.Audio => _audio.Panel,
            _ => _overlay
        };
        _document.ModalRoot = null;
        _document.ModalRoot = active;
    }
}
