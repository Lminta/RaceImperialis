using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

internal sealed class CockpitLogDisplay
{
    private const int Capacity = 4;
    private const int Width = 462;
    private const int Height = 130;
    private readonly UiPanel _readouts;
    private readonly UiText _warning;
    private readonly UiText[] _rows = new UiText[Capacity];
    private readonly (string? Text, bool Alert)[] _entries = new (string?, bool)[Capacity];

    public CockpitLogDisplay(UiPanel cockpit)
    {
        // Mount the log above the other instrument, over the passenger-side upper vent.
        var housing = cockpit.Add(new UiPanel("view.log")
        {
            Style = new() { Position = new(1024, 639), Width = Width, Height = Height }
        });
        housing.Add(new UiCanvas("view.log-bezel")
        {
            Style = UiStyle.Fill, ViewBox = new(0, 0, Width, Height),
            Drawing = CockpitRunDisplay.DrawBezel(Height, showDividers: false)
        });
        _readouts = housing.Add(new UiPanel("view.log-readouts") { Style = UiStyle.Fill, Visible = false });
        _readouts.Add(new UiText("view.log-label")
        {
            Text = "LOG", Font = new("monospace", 19, 700),
            Style = new() { Position = new(31, 13), Color = "#dba560" }
        });
        _warning = _readouts.Add(new UiText("view.log-warning")
        {
            Font = new("monospace", 19, 700), TextAlignment = UiAlignment.End,
            Style = new() { Position = new(147, 13), Width = 283, Color = "#ff9a81" }
        });
        _readouts.Add(new UiPanel("view.log-divider")
        {
            Style = new() { Position = new(30, 37), Width = 402, Height = 1, Background = "#805333" }
        });
        for (var row = 0; row < _rows.Length; row++)
        {
            _rows[row] = _readouts.Add(new UiText($"view.log-entry-{row}")
            {
                Font = new("monospace", 19, 700), Visible = false, MaxLines = 1, Wrap = true,
                Style = new() { Position = new(31, 38 + 20 * row), Width = 400 }
            });
        }
    }

    public void Bind(RunSession run)
    {
        Add("RUN STARTED");
        run.Rewards.Absolved += pass => Add($"ABSOLVED  +{pass.Reputation} REP" +
            (pass.Donation > 0 ? $"  +{pass.Donation} MONEY" : ""));
        run.Durability.Impacted += hit => Add($"IMPACT  −{Math.Ceiling(hit.Damage)} DUR" +
            (hit.Penalty > 0 ? $"  −{hit.Penalty} REP" : ""), alert: true);
        run.RunEnded += result =>
        {
            if (result.Outcome == RunOutcome.Wrecked) Add("CAR WRECKED", alert: true);
        };
    }

    public void Update(RunSession? run)
    {
        _readouts.Visible = run is { Result: null or { Outcome: RunOutcome.Wrecked } };
        _warning.Text = run is { Result: null, WarningSeconds: { } seconds }
            ? $"KEEP MOVING  {Math.Ceiling(seconds)}"
            : "";
    }

    private void Add(string text, bool alert = false)
    {
        Array.Copy(_entries, 0, _entries, 1, Capacity - 1);
        _entries[0] = (text, alert);
        for (var row = 0; row < _rows.Length; row++)
        {
            var entry = _entries[row];
            var label = _rows[row];
            label.Visible = entry.Text != null;
            if (entry.Text is not { } message) continue;
            label.Text = message;
            label.Style = label.Style with
            {
                Color = entry.Alert ? "#ffa18a" : "#ffce87",
                Opacity = row == 0 ? 1 : .73f
            };
        }
    }
}
