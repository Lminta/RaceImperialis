using System.Globalization;
using System.Numerics;
using RaceImperialis.Audio;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.UI;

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
    private readonly RendererSettings _settings;
    private readonly GraphicsPreferences _graphicsPreferences;
    private readonly AudioPreferences _audioPreferences;
    private readonly Action _onStart;
    private readonly Action _onContinue;
    private readonly Action _onRestart;
    private readonly Action _onExitToMainMenu;
    private readonly Action _onExitApp;
    private readonly Action<RendererSettings> _applyGraphics;
    private readonly Action<SoundSettings> _applyAudio;

    private readonly UiText _controlsHint;
    private readonly UiPanel _overlay, _scrim;
    private readonly UiImage _mainBackground, _pauseBackground;
    private readonly UiPanel _mainPanel, _pausePanel, _optionsPanel, _graphicsPanel, _graphicsFields, _audioPanel;
    private readonly UiText _graphicsError, _audioError;
    private readonly UiSlider _masterSlider, _musicSlider, _sfxSlider;
    private readonly UiText _masterValue, _musicValue, _sfxValue;

    private GraphicsOptions _graphicsDraft = null!;
    private AudioOptions _audioDraft = null!;
    private SoundSettings _audioBeforeEdit = null!;
    private MenuScreen _returnTo = MenuScreen.Main;
    private bool _suppressSliderEvents;
    private bool _compactLayout;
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
        _settings = settings;
        _graphicsPreferences = graphicsPreferences;
        _audioPreferences = audioPreferences;
        _onStart = onStart;
        _onContinue = onContinue;
        _onRestart = onRestart;
        _onExitToMainMenu = onExitToMainMenu;
        _onExitApp = onExitApp;
        _applyGraphics = applyGraphics;
        _applyAudio = applyAudio;

        _controlsHint = document.Root.Add(new UiText("driving-controls")
        {
            Text = "W accelerate · S reverse · A/D steer · Space brake\nV camera · Mouse look · Esc menu",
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

        // Graphics submenu
        _graphicsPanel = _overlay.Add(Card("graphics-panel", 520));
        _graphicsPanel.Add(Heading("graphics-title", "Graphics", 24));
        _graphicsFields = _graphicsPanel.Add(new UiPanel("graphics-fields")
        {
            Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Column, Gap = 6 }
        });
        _graphicsError = _graphicsPanel.Add(new UiText("graphics-error")
        {
            Wrap = true, Visible = false,
            Style = new() { Width = UiLength.Percent(1), Color = "#ffb4a8" }
        });
        var graphicsActions = _graphicsPanel.Add(new UiPanel("graphics-actions")
        {
            Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Row, Justify = UiJustify.SpaceBetween, Gap = 8 }
        });
        ActionButton(graphicsActions, "graphics-defaults", "Defaults", () =>
        {
            _graphicsDraft = _graphicsPreferences.Defaults;
            SetError(_graphicsError, "");
            BuildGraphicsFields();
        });
        ActionButton(graphicsActions, "graphics-cancel", "Cancel", () => Show(MenuScreen.Options));
        ActionButton(graphicsActions, "graphics-apply", "Apply", () =>
        {
            try
            {
                _applyGraphics(_graphicsDraft.ToRendererSettings(_settings));
                _graphicsPreferences.SaveAsync().GetAwaiter().GetResult();
                Show(MenuScreen.Options);
            }
            catch (Exception ex) { SetError(_graphicsError, ex.Message); }
        });

        // Music & Sound submenu
        _audioPanel = _overlay.Add(Card("audio-panel", 480));
        _audioPanel.Add(Heading("audio-title", "Music & Sound", 24));
        (_masterSlider, _masterValue) = VolumeControl(_audioPanel, "audio-master", "Master volume", value =>
        {
            _audioDraft.MasterVolume = value;
            PreviewAudio();
        });
        (_musicSlider, _musicValue) = VolumeControl(_audioPanel, "audio-music", "Music volume", value =>
        {
            _audioDraft.MusicVolume = value;
            PreviewAudio();
        });
        (_sfxSlider, _sfxValue) = VolumeControl(_audioPanel, "audio-sfx", "Sound effects", value =>
        {
            _audioDraft.SfxVolume = value;
            PreviewAudio();
        });
        _audioError = _audioPanel.Add(new UiText("audio-error")
        {
            Wrap = true, Visible = false,
            Style = new() { Width = UiLength.Percent(1), Color = "#ffb4a8" }
        });
        var audioActions = _audioPanel.Add(new UiPanel("audio-actions")
        {
            Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Row, Justify = UiJustify.SpaceBetween, Gap = 8 }
        });
        ActionButton(audioActions, "audio-defaults", "Defaults", () =>
        {
            _audioDraft = _audioPreferences.Defaults;
            SetError(_audioError, "");
            SyncAudioSliders();
            PreviewAudio();
        });
        ActionButton(audioActions, "audio-cancel", "Cancel", CancelAudio);
        ActionButton(audioActions, "audio-apply", "Apply", () =>
        {
            try
            {
                _audioPreferences.Apply(_audioDraft);
                _applyAudio(_audioPreferences.Current);
                _audioPreferences.SaveAsync().GetAwaiter().GetResult();
                Show(MenuScreen.Options);
            }
            catch (Exception ex) { SetError(_audioError, ex.Message); }
        });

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
        _graphicsDraft = GraphicsOptions.From(_settings);
        SetError(_graphicsError, "");
        BuildGraphicsFields();
        Show(MenuScreen.Graphics);
    }

    public void OpenAudio()
    {
        _audioBeforeEdit = _audioPreferences.Current;
        _audioDraft = AudioOptions.From(_audioBeforeEdit);
        SetError(_audioError, "");
        SyncAudioSliders();
        Show(MenuScreen.Audio);
    }

    public void Close()
    {
        Screen = MenuScreen.None;
        _overlay.Visible = false;
        _mainPanel.Visible = false;
        _pausePanel.Visible = false;
        _optionsPanel.Visible = false;
        _graphicsPanel.Visible = false;
        _audioPanel.Visible = false;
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
                CancelAudio();
                break;
            case MenuScreen.Main:
                break;
        }
    }

    public void UpdateViewport(Vector2 viewport)
    {
        if (viewport == _lastViewport) return;
        _lastViewport = viewport;
        var compact = viewport.Y < 500;
        _mainPanel.Style = _mainPanel.Style with
        {
            Width = MathF.Min(340, MathF.Max(240, viewport.X - 48)),
            Anchor = viewport.X < 680 ? new(.5f) : new(.07f, .5f),
            Pivot = viewport.X < 680 ? new(.5f) : new(0, .5f)
        };
        _pausePanel.Style = _pausePanel.Style with { Width = MathF.Min(340, MathF.Max(240, viewport.X - 32)) };
        _optionsPanel.Style = _optionsPanel.Style with { Width = MathF.Min(380, MathF.Max(260, viewport.X - 32)) };
        _graphicsPanel.Style = _graphicsPanel.Style with
        {
            Width = MathF.Min(520, MathF.Max(280, viewport.X - 32)),
            Padding = compact ? new(14, 10) : new(24, 20),
            Gap = compact ? 6 : 10
        };
        _graphicsFields.Style = _graphicsFields.Style with { Gap = compact ? 4 : 6 };
        _audioPanel.Style = _audioPanel.Style with
        {
            Width = MathF.Min(480, MathF.Max(280, viewport.X - 32)),
            Padding = compact ? new(16, 12) : new(24, 22),
            Gap = compact ? 8 : 14
        };
        if (_compactLayout != compact)
        {
            _compactLayout = compact;
            if (Screen == MenuScreen.Graphics) BuildGraphicsFields();
        }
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
        _graphicsPanel.Visible = screen == MenuScreen.Graphics;
        _audioPanel.Visible = screen == MenuScreen.Audio;
        var active = screen switch
        {
            MenuScreen.Main => _mainPanel,
            MenuScreen.Pause => _pausePanel,
            MenuScreen.Options => _optionsPanel,
            MenuScreen.Graphics => _graphicsPanel,
            MenuScreen.Audio => _audioPanel,
            _ => _overlay
        };
        _document.ModalRoot = null;
        _document.ModalRoot = active;
    }

    private void CancelAudio()
    {
        if (_audioBeforeEdit != null)
        {
            _audioPreferences.Apply(AudioOptions.From(_audioBeforeEdit));
            _applyAudio(_audioPreferences.Current);
        }
        Show(MenuScreen.Options);
    }

    private void PreviewAudio()
    {
        try
        {
            _audioPreferences.Apply(_audioDraft);
            _applyAudio(_audioPreferences.Current);
            SetError(_audioError, "");
        }
        catch (Exception ex) { SetError(_audioError, ex.Message); }
    }

    private void SyncAudioSliders()
    {
        _suppressSliderEvents = true;
        try
        {
            _masterSlider.Value = _audioDraft.MasterVolume;
            _musicSlider.Value = _audioDraft.MusicVolume;
            _sfxSlider.Value = _audioDraft.SfxVolume;
            _masterValue.Text = Percent(_audioDraft.MasterVolume);
            _musicValue.Text = Percent(_audioDraft.MusicVolume);
            _sfxValue.Text = Percent(_audioDraft.SfxVolume);
        }
        finally { _suppressSliderEvents = false; }
    }

    private (UiSlider Slider, UiText Readout) VolumeControl(UiElement parent, string idPrefix, string label, Action<float> changed)
    {
        var group = parent.Add(new UiPanel(idPrefix + "-row")
        {
            Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Column, Gap = 6 }
        });
        var header = group.Add(new UiPanel(idPrefix + "-header")
        {
            Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Row, Justify = UiJustify.SpaceBetween }
        });
        header.Add(new UiText(idPrefix + "-label") { Text = label, Font = new(Size: 15, Weight: 600) });
        var readout = header.Add(new UiText(idPrefix + "-value")
        {
            Text = "100%", Font = new("monospace", 15, 700),
            Style = new() { Color = "#f5e6c4" }
        });
        var slider = group.Add(new UiSlider(idPrefix + "-slider")
        {
            Label = label, Step = .05f,
            Style = new()
            {
                Width = UiLength.Percent(1), Height = 22, CornerRadius = 4,
                Background = "#1b2736", BorderWidth = 1
            }
        });
        slider.ValueChanged += value =>
        {
            var snapped = MathF.Round(value * 100) / 100f;
            readout.Text = Percent(snapped);
            if (!_suppressSliderEvents) changed(snapped);
        };
        return (slider, readout);
    }

    private void BuildGraphicsFields()
    {
        _graphicsFields.Children.Clear();
        var fontSize = _compactLayout ? 13 : 14;
        var padding = _compactLayout ? new UiThickness(10, 4) : new UiThickness(12, 7);
        void Cycle(string id, string label, Func<string> value, Action next)
        {
            UiButton? button = null;
            button = new UiButton(id)
            {
                Text = label + ": " + value(),
                Font = new(Size: fontSize),
                Style = new() { Width = UiLength.Percent(1), Padding = padding, CornerRadius = 5, BorderWidth = 1 }
            };
            button.Clicked += _ => { next(); button.Text = label + ": " + value(); };
            _graphicsFields.Add(button);
        }
        Cycle("graphics-resolution", "Resolution", () => $"{_graphicsDraft.Width} × {_graphicsDraft.Height}", () =>
        {
            var presets = GraphicsOptions.ResolutionPresets;
            var index = presets.ToList().FindIndex(p => p.Width == _graphicsDraft.Width && p.Height == _graphicsDraft.Height);
            _graphicsDraft.SelectResolution(presets[(index + 1) % presets.Count].Value);
        });
        Cycle("graphics-fps", "FPS limit", () => _graphicsDraft.TargetFPS.ToString(CultureInfo.InvariantCulture), () =>
        {
            int[] values = [30, 60, 90, 120, 144, 165, 240, 360];
            _graphicsDraft.TargetFPS = values[(Array.IndexOf(values, _graphicsDraft.TargetFPS) + 1) % values.Length];
        });
        Cycle("graphics-anisotropy", "Anisotropy", () => _graphicsDraft.MaxAnisotropy + "×",
            () => _graphicsDraft.MaxAnisotropy = (ushort)(_graphicsDraft.MaxAnisotropy >= 16 ? 1 : _graphicsDraft.MaxAnisotropy * 2));
        Cycle("graphics-columns", "Columns", () => "Every " + _graphicsDraft.ColumnInterlaceFactor,
            () => _graphicsDraft.ColumnInterlaceFactor = _graphicsDraft.ColumnInterlaceFactor % 3 + 1);
        Cycle("graphics-fov", "Field of view", () => _graphicsDraft.FovDegrees.ToString("0", CultureInfo.InvariantCulture) + "°",
            () => _graphicsDraft.FovDegrees = _graphicsDraft.FovDegrees >= 120 ? 50 : _graphicsDraft.FovDegrees + 5);
        Cycle("graphics-render-distance", "Render distance", () => _graphicsDraft.RenderDistance.ToString("0", CultureInfo.InvariantCulture), () =>
        {
            _graphicsDraft.RenderDistance = _graphicsDraft.RenderDistance >= 120 ? 20 : _graphicsDraft.RenderDistance + 10;
            _graphicsDraft.FogStartDistance = Math.Min(_graphicsDraft.FogStartDistance, _graphicsDraft.RenderDistance - 1);
        });
        Cycle("graphics-fog-start", "Fog start", () => _graphicsDraft.FogStartDistance.ToString("0", CultureInfo.InvariantCulture),
            () => _graphicsDraft.FogStartDistance = (_graphicsDraft.FogStartDistance + 5) % _graphicsDraft.RenderDistance);
    }

    private static UiPanel Card(string id, float width, bool leftAnchored = false) => new(id)
    {
        Visible = false,
        Style = new()
        {
            Anchor = leftAnchored ? new(.07f, .5f) : new(.5f),
            Pivot = leftAnchored ? new(0, .5f) : new(.5f),
            Width = width,
            Padding = new(24, 22),
            Layout = UiLayoutMode.Column,
            Gap = 10,
            Background = leftAnchored ? "#0b111ad9" : "#0b111ae6",
            BorderColor = "#a8863d",
            BorderWidth = 1.5f,
            CornerRadius = 10
        }
    };

    private static UiText Heading(string id, string text, float size) => new(id)
    {
        Text = text,
        Role = "heading",
        Font = new(Size: size, Weight: 700),
        Style = new() { Color = "#f5e6c4", Margin = new(0, 0, 0, 4) }
    };

    private static UiButton MenuButton(UiElement parent, string id, string text, Action click)
    {
        var button = parent.Add(new UiButton(id)
        {
            Text = text,
            Font = new(Size: 16, Weight: 600),
            Style = new() { Width = UiLength.Percent(1), Padding = new(14, 11), CornerRadius = 6, BorderWidth = 1 }
        });
        button.Clicked += _ => click();
        return button;
    }

    private static UiButton ActionButton(UiElement parent, string id, string text, Action click)
    {
        var button = parent.Add(new UiButton(id)
        {
            Text = text,
            Font = new(Size: 14, Weight: 600),
            Style = new() { Grow = 1, Padding = new(12, 8), CornerRadius = 5, BorderWidth = 1 }
        });
        button.Clicked += _ => click();
        return button;
    }

    private static void SetError(UiText target, string message)
    {
        target.Text = message;
        target.Visible = !string.IsNullOrEmpty(message);
    }

    private static string Percent(float value) =>
        Math.Clamp((int)MathF.Round(value * 100), 0, 100).ToString(CultureInfo.InvariantCulture) + "%";
}
