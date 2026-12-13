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
        // The lower screen uses the passenger-side center vent recess.
        var housing = cockpit.Add(new UiPanel("view.log")
        {
            Style = new() { Position = new(1024, 726), Width = Width, Height = Height }
        });
        housing.Add(new UiCanvas("view.log-bezel")
        {
            Style = UiStyle.Fill, ViewBox = new(0, 0, Width, Height),
            Drawing = CockpitRunDisplay.DrawBezel(Height, showDividers: false)
        });
        _readouts = housing.Add(new UiPanel("view.log-readouts") { Style = UiStyle.Fill, Visible = false });
        _warning = _readouts.Add(new UiText("view.log-warning")
        {
            Font = new("monospace", 17, 700), TextAlignment = UiAlignment.End, Visible = false,
            Style = new() { Position = new(147, 99), Width = 283, Color = "#ff9a81" }
        });
        for (var row = 0; row < _rows.Length; row++)
        {
            _rows[row] = _readouts.Add(new UiText($"view.log-entry-{row}")
            {
                Font = new("monospace", 20, 700), Visible = false, MaxLines = 1, Wrap = true,
                Style = new() { Position = new(31, 15 + 20 * row), Width = 400 }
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
        var seconds = run is { Result: null } ? run.WarningSeconds : null;
        _warning.Visible = seconds.HasValue;
        if (seconds is { } remaining) _warning.Text = $"KEEP MOVING  {Math.Ceiling(remaining)}";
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
