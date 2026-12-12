using System.Globalization;
using System.Numerics;
using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

/// <summary>Application-owned HUD content built entirely from engine UI controls.</summary>
public sealed class ExampleHud : IDisposable
{
    private const string CockpitTextures = "textures/highway/cockpit/";
    private static readonly Vector2 CockpitSize = new(1672, 941);
    private readonly UiPanel _view, _speed;
    private readonly UiPanel _cockpit;
    private readonly UiImage _wheel, _pendant;
    private readonly CockpitSpeedDisplay _cockpitSpeed;
    private readonly UiText _speedValue, _fps;
    private Vector2 _viewport;

    public UiDocument Document { get; } = new() { ScaleMode = UiScaleMode.Pixels };

    public ExampleHud()
    {
        Document.Theme = new()
        {
            Font = new(Size: 16),
            Foreground = "#f3efe4",
            Button = "#141d29e6",
            ButtonHover = "#223247f2",
            ButtonPressed = "#2d2415f5",
            Accent = "#d4a94e",
            Border = "#8a6f3a",
            Disabled = "#66717a"
        };
        _view = Document.Root.Add(new UiPanel("view") { Style = UiStyle.Fill with { ZIndex = -10 } });
        _cockpit = _view.Add(new UiPanel("view.art")
        {
            Style = new() { Width = CockpitSize.X, Height = CockpitSize.Y, TransformOrigin = Vector2.Zero }
        });
        _pendant = _cockpit.Add(new UiImage("view.pendant")
        {
            Source = CockpitTextures + "pendant.png",
            Style = new() { Position = new(1495, 34), Width = 122, Height = 330, TransformOrigin = new(.5f, 0) }
        });
        _cockpit.Add(new UiImage("view.cockpit") { Source = CockpitTextures + "cockpit.png", Style = UiStyle.Fill });
        _cockpitSpeed = new(_cockpit);
        _wheel = _view.Add(new UiImage("view.wheel") { Source = CockpitTextures + "steering-wheel.png" });
        _fps = Document.Root.Add(Text("fps", "", new(Size: 11)));
        _fps.Style = new() { Anchor = new(0, 1), Pivot = new(0, 1), Position = new(8, -8), Padding = new(5, 3), Background = "#111923b3", CornerRadius = 3, ZIndex = 10 };

        _speed = Document.Root.Add(new UiPanel("speed") { Label = "Speedometer",
            Style = new() { Anchor = new(0, 1), Pivot = new(0, 1), Position = new(12, -36), Layout = UiLayoutMode.Row, Alignment = UiAlignment.End, Gap = 8 } });
        _speedValue = _speed.Add(Text("speed-value", "0", new("monospace", 64, 700, true)));
        _speed.Add(Text("speed-unit", "km/h", font: new(Size: 16)));
    }

    private static UiText Text(string id, string text, UiFont? font = null) => new(id)
    {
        Text = text, Font = font,
        Style = new() { TextOutlineColor = "#071018", TextOutlineWidth = 2 }
    };

    public void Update(GameScene scene, ExampleRenderFrame frame, Vector2 viewport, int? fps, bool showGameplayHud = true)
    {
        var resized = viewport != _viewport;
        _viewport = viewport;
        var cockpit = frame.FirstPerson.Kind == FirstPersonViewKind.Cockpit;
        _view.Visible = showGameplayHud && cockpit;
        _fps.Visible = showGameplayHud;
        _speed.Visible = showGameplayHud && !cockpit;
        if (resized)
        {
            var scale = viewport / CockpitSize;
            var wheelSize = 396 * MathF.Min(scale.X, scale.Y);
            _cockpit.Style = _cockpit.Style with { Scale = scale };
            _wheel.Style = new() { Anchor = new(.42f, 1.015f), Pivot = new(.5f), Width = wheelSize, Height = wheelSize };
            _speedValue.Font = _speedValue.Font! with { Size = Math.Clamp(viewport.Y / 12, 28, 72) };
        }

        _fps.Text = (fps?.ToString(CultureInfo.InvariantCulture) ?? "—") + " FPS";
        var speed = MathF.Round(scene.Player.Controller.Speed * GameplaySettings.KilometersPerHourPerBlockPerSecond)
            .ToString("0", CultureInfo.InvariantCulture);
        if (_view.Visible)
        {
            _wheel.Rotation = frame.FirstPerson.WheelRotation;
            _pendant.Rotation = frame.FirstPerson.PendantRotation;
            _cockpitSpeed.Update(speed);
        }
        else if (_speed.Visible) _speedValue.Text = speed;
    }

    public void Dispose() => Document.Dispose();
}
