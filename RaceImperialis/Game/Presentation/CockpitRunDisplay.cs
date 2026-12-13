using System.Globalization;
using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

internal sealed class CockpitRunDisplay
{
    private const int Width = 462;
    private const int Height = 84;
    private const int ColumnWidth = 140;
    private const string Amber = "#ffbe62";
    private readonly UiPanel _readouts;
    private readonly UiText _durability, _money, _reputation;

    public CockpitRunDisplay(UiPanel cockpit)
    {
        // Mount the instrument in the center vent recess of the 1672 × 941 cockpit art.
        var housing = cockpit.Add(new UiPanel("view.run-display")
        {
            Style = new() { Position = new(1024, 772), Width = Width, Height = Height }
        });
        housing.Add(new UiCanvas("view.run-bezel")
        {
            Style = UiStyle.Fill, ViewBox = new(0, 0, Width, Height), Drawing = DrawBezel()
        });
        _readouts = housing.Add(new UiPanel("view.run-readouts") { Style = UiStyle.Fill, Visible = false });
        _durability = AddReadout("durability", "DURABILITY", 0);
        _money = AddReadout("money", "MONEY", 1);
        _reputation = AddReadout("reputation", "REPUTATION", 2);
    }

    private UiText AddReadout(string id, string label, int column)
    {
        var left = 21 + ColumnWidth * column;
        _readouts.Add(new UiText("view.run-" + id + "-label")
        {
            Text = label, Font = new("monospace", 20, 700), TextAlignment = UiAlignment.Center,
            Style = new() { Position = new(left, 10), Width = ColumnWidth, Color = "#dba560" }
        });
        return _readouts.Add(new UiText("view.run-" + id)
        {
            Font = new("monospace", 33, 700), TextAlignment = UiAlignment.Center,
            Style = new() { Position = new(left, 33), Width = ColumnWidth, Color = Amber }
        });
    }

    public void Update(RunSession? run)
    {
        _readouts.Visible = run is { Result: null or { Outcome: RunOutcome.Wrecked } };
        if (!_readouts.Visible || run is null) return;

        var durability = run.Durability.Fraction;
        _durability.Text = Math.Ceiling(durability * 100).ToString(CultureInfo.InvariantCulture) + "%";
        var color = durability <= .25 ? "#ff8066" : Amber;
        if (_durability.Style.Color != color) _durability.Style = _durability.Style with { Color = color };
        SetNumber(_money, run.Rewards.Money);
        SetNumber(_reputation, run.Rewards.Reputation);
    }

    private static void SetNumber(UiText readout, int value)
    {
        var digits = value.ToString(CultureInfo.InvariantCulture);
        if (readout.Text == digits) return;
        readout.Text = digits;
        var size = Math.Min(33, 208f / digits.Length);
        if (readout.Font!.Size != size) readout.Font = readout.Font with { Size = size };
    }

    internal static UiDrawing DrawBezel(int height = Height, bool showDividers = true)
    {
        var drawing = new UiDrawingBuilder()
            .Polygon([new(2, 12), new(12, 2), new(450, 2), new(460, 12), new(460, height - 11),
                new(450, height - 2), new(12, height - 2), new(2, height - 11)], "#2f2822", "#18130f", 4)
            .Polyline([new(5, 12), new(13, 4), new(449, 4), new(457, 12)], "#8c7761", 2)
            .Polygon([new(18, 13), new(25, 8), new(437, 8), new(444, 13), new(444, height - 14),
                new(437, height - 8), new(25, height - 8), new(18, height - 14)], "#1b1009", "#76502b", 2)
            .Polyline([new(22, 15), new(440, 15)], "#2e1c10", 2);
        for (var column = 1; showDividers && column <= 2; column++)
        {
            var x = 21 + ColumnWidth * column;
            drawing.Polyline([new(x, 18), new(x, height - 17)], "#533019", 1.5f);
        }
        foreach (var x in new[] { 10, 452 })
        {
            var middle = height / 2f + 1;
            drawing.Circle(new(x, middle), 4.5f, "#41372b", "#a08a70")
                .Polyline([new(x - 2, middle + 1), new(x + 2, middle - 1)], "#191510", 1.5f);
        }
        return drawing.Build();
    }
}
