using System.Numerics;
using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

internal sealed class CockpitSpeedDisplay
{
    private const int DigitPitch = 38;
    private const int DisplayWidth = 3 * DigitPitch;
    private const int DisplayHeight = 48;
    private static readonly byte[] DigitMasks = [0x3f, 0x06, 0x5b, 0x4f, 0x66, 0x6d, 0x7d, 0x07, 0x7f, 0x6f];
    // Segment order starts at the top, moves clockwise, and ends at the center.
    private static readonly Vector2[][] Segments =
    [
        [new(5, 0), new(27, 0), new(30, 3), new(27, 6), new(5, 6), new(2, 3)],
        [new(32, 5), new(32, 21), new(29, 24), new(26, 21), new(26, 8), new(29, 5)],
        [new(32, 27), new(32, 43), new(29, 43), new(26, 40), new(26, 27), new(29, 24)],
        [new(5, 42), new(27, 42), new(30, 45), new(27, 48), new(5, 48), new(2, 45)],
        [new(0, 27), new(3, 24), new(6, 27), new(6, 40), new(3, 43), new(0, 43)],
        [new(0, 5), new(3, 5), new(6, 8), new(6, 21), new(3, 24), new(0, 21)],
        [new(7, 21), new(25, 21), new(28, 24), new(25, 27), new(7, 27), new(4, 24)]
    ];

    private readonly UiCanvas _digits;
    private readonly UiPanel _fuel;
    private readonly UiText _fuelPercent;
    private string? _speed;

    public CockpitSpeedDisplay(UiPanel cockpit)
    {
        _digits = cockpit.Add(new UiCanvas("view.speed")
        {
            Style = new() { Position = new(493, 729), Width = DisplayWidth, Height = DisplayHeight },
            ViewBox = new(0, 0, DisplayWidth, DisplayHeight)
        });
        cockpit.Add(new UiText("view.speed-unit")
        {
            Text = "km/h", Font = new("monospace", 17, 700),
            Style = new() { Position = new(618, 747), Color = "#e8a251" }
        });
        _fuel = cockpit.Add(new UiPanel("view.fuel")
        {
            Style = new() { Position = new(407, 751), Width = 76, Height = 55 }, Visible = false
        });
        _fuel.Add(new UiText("view.fuel-label")
        {
            Text = "FUEL", Font = new("monospace", 19, 700), TextAlignment = UiAlignment.Center,
            Style = new() { Width = 76, Color = "#e8a251" }
        });
        _fuelPercent = _fuel.Add(new UiText("view.fuel-percent")
        {
            Font = new("monospace", 27, 700), TextAlignment = UiAlignment.Center,
            Style = new() { Position = new(0, 18), Width = 76, Color = "#ffbe62" }
        });
    }

    public void Update(string speed, int? fuel)
    {
        _fuel.Visible = fuel.HasValue;
        if (fuel is { } percent)
        {
            _fuelPercent.Text = $"{percent}%";
            var color = percent <= 15 ? "#ffa18a" : "#ffbe62";
            if (_fuelPercent.Style.Color != color) _fuelPercent.Style = _fuelPercent.Style with { Color = color };
        }
        if (speed == _speed) return;
        _speed = speed;
        _digits.Label = speed + " km/h";

        var drawing = new UiDrawingBuilder();
        var places = Math.Max(3, speed.Length);
        var leadingPlaces = places - speed.Length;
        var scale = 3f / places;
        for (var place = 0; place < places; place++)
        {
            var mask = place < leadingPlaces ? 0 : DigitMasks[speed[place - leadingPlaces] - '0'];
            drawing.Transform = Matrix3x2.CreateTranslation(place * DigitPitch, 0) * Matrix3x2.CreateScale(scale, 1);
            for (var segment = 0; segment < Segments.Length; segment++)
            {
                var lit = (mask & (1 << segment)) != 0;
                drawing.Polygon(Segments[segment], lit ? "#ffbe62" : "#9a4f253b", lit ? "#d46e35a0" : null, 2);
            }
        }
        _digits.Drawing = drawing.Build();
    }
}
