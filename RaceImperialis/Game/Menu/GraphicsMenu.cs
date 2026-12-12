using System.Globalization;
using System.Numerics;
using WolfSlop.Engine.Graphics;
using WolfSlop.Engine.UI;
using static RaceImperialis.Game.MenuControls;

namespace RaceImperialis.Game;

internal sealed class GraphicsMenu
{
    private const float CardWidth = 520;
    private static readonly int[] FrameRateLimits = [30, 60, 90, 120, 144, 165, 240, 360];

    private readonly RendererSettings _settings;
    private readonly GraphicsPreferences _preferences;
    private readonly Action<RendererSettings> _apply;
    private readonly Action _back;
    private readonly UiPanel _fields;
    private readonly UiText _error;
    private GraphicsOptions _draft;
    private bool _compactLayout;

    public UiPanel Panel { get; }

    public GraphicsMenu(RendererSettings settings, GraphicsPreferences preferences, Action<RendererSettings> apply, Action back)
    {
        _settings = settings;
        _preferences = preferences;
        _apply = apply;
        _back = back;
        _draft = GraphicsOptions.From(settings);
        Panel = Card("graphics-panel", CardWidth);
        Panel.Add(Heading("graphics-title", "Graphics", 24));
        _fields = Panel.Add(new UiPanel("graphics-fields")
        {
            Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Column, Gap = 6 }
        });
        _error = Panel.Add(ErrorText("graphics-error"));
        var actions = Panel.Add(ActionRow("graphics-actions"));
        ActionButton(actions, "graphics-defaults", "Defaults", () => Edit(_preferences.Defaults));
        ActionButton(actions, "graphics-cancel", "Cancel", _back);
        ActionButton(actions, "graphics-apply", "Apply", Apply);
    }

    public void Open() => Edit(GraphicsOptions.From(_settings));

    public void Resize(Vector2 viewport)
    {
        var compact = viewport.Y < 500;
        Panel.Style = Panel.Style with
        {
            Width = MathF.Min(CardWidth, MathF.Max(280, viewport.X - 32)),
            Padding = compact ? new(14, 10) : new(24, 20),
            Gap = compact ? 6 : 10
        };
        _fields.Style = _fields.Style with { Gap = compact ? 4 : 6 };
        if (_compactLayout == compact) return;

        _compactLayout = compact;
        if (Panel.Visible) BuildGraphicsFields();
    }

    private void Edit(GraphicsOptions options)
    {
        _draft = options;
        SetError(_error, "");
        BuildGraphicsFields();
    }

    private void Apply()
    {
        RendererSettings? previous = null;
        try
        {
            var next = _draft.ToRendererSettings(_settings);
            previous = GraphicsOptions.From(_settings).ToRendererSettings(_settings);
            _apply(next);
            _preferences.SaveAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            var message = ex.Message;
            if (previous != null)
            {
                try { _apply(previous); }
                catch (Exception rollback) { message += "\nCould not restore the previous graphics settings. " + rollback.Message; }
            }
            SetError(_error, message);
            return;
        }
        _back();
    }

    private void BuildGraphicsFields()
    {
        _fields.Children.Clear();
        var fontSize = _compactLayout ? 13 : 14;
        var padding = _compactLayout ? new UiThickness(10, 4) : new UiThickness(12, 7);
        void Cycle(string id, string label, Func<string> value, Action next)
        {
            var button = new UiButton(id)
            {
                Text = label + ": " + value(),
                Font = new(Size: fontSize),
                Style = new() { Width = UiLength.Percent(1), Padding = padding, CornerRadius = 5, BorderWidth = 1 }
            };
            button.Clicked += _ => { next(); button.Text = label + ": " + value(); };
            _fields.Add(button);
        }
        Cycle("graphics-resolution", "Resolution", () => $"{_draft.Width} × {_draft.Height}", () =>
        {
            var presets = GraphicsOptions.ResolutionPresets;
            var current = new GraphicsResolution(_draft.Width, _draft.Height);
            var next = presets.SkipWhile(preset => preset != current).Skip(1).FirstOrDefault(presets[0]);
            _draft.Width = next.Width;
            _draft.Height = next.Height;
        });
        Cycle("graphics-fps", "FPS limit", () => _draft.TargetFPS.ToString(CultureInfo.InvariantCulture), () =>
        {
            _draft.TargetFPS = FrameRateLimits[(Array.IndexOf(FrameRateLimits, _draft.TargetFPS) + 1) % FrameRateLimits.Length];
        });
        Cycle("graphics-anisotropy", "Anisotropy", () => _draft.MaxAnisotropy + "×",
            () => _draft.MaxAnisotropy = (ushort)(_draft.MaxAnisotropy >= 16 ? 1 : _draft.MaxAnisotropy * 2));
        Cycle("graphics-columns", "Columns", () => "Every " + _draft.ColumnInterlaceFactor,
            () => _draft.ColumnInterlaceFactor = _draft.ColumnInterlaceFactor % 3 + 1);
        Cycle("graphics-fov", "Field of view", () => _draft.FovDegrees.ToString("0", CultureInfo.InvariantCulture) + "°",
            () => _draft.FovDegrees = _draft.FovDegrees >= 120 ? 50 : _draft.FovDegrees + 5);
        Cycle("graphics-render-distance", "Render distance", () => _draft.RenderDistance.ToString("0", CultureInfo.InvariantCulture), () =>
        {
            _draft.RenderDistance = _draft.RenderDistance >= GeneratedHighway.MaxRenderDistance
                ? 20 : Math.Min(_draft.RenderDistance + 10, GeneratedHighway.MaxRenderDistance);
            _draft.FogStartDistance = Math.Min(_draft.FogStartDistance, _draft.RenderDistance - 1);
        });
        Cycle("graphics-fog-start", "Fog start", () => _draft.FogStartDistance.ToString("0", CultureInfo.InvariantCulture),
            () => _draft.FogStartDistance = (_draft.FogStartDistance + 5) % _draft.RenderDistance);
    }
}
