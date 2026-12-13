using WolfSlop.Engine.UI;
using static RaceImperialis.Game.MenuControls;

namespace RaceImperialis.Game;

internal sealed class ResultsMenu
{
    public UiPanel Panel { get; } = Card("menu-results", 398);
    private readonly UiText _title, _time, _passes, _earned, _penalty, _donations, _banked, _totals, _error;

    public ResultsMenu(Action retry, Action main)
    {
        Panel.Style = Panel.Style with { Gap = 6, Background = "#171111f5", Padding = new(22, 16) };
        _title = Panel.Add(Heading("results-title", "", 25));
        _time = Row("time", "Time survived");
        _passes = Row("passes", "Civilians absolved");
        _earned = Row("rep", "Reputation earned");
        _penalty = Row("penalty", "Collision penalties");
        _donations = Row("donations", "Donations");
        _banked = Panel.Add(new UiText("results-banked")
        {
            Font = new(Size: 16, Weight: 700), Style = new() { Color = "#ffdc8b", Padding = new(0, 4) }
        });
        _totals = Panel.Add(new UiText("results-totals") { Font = new(Size: 14) });
        _error = Panel.Add(ErrorText("results-warning"));
        var buttons = Panel.Add(ActionRow("results-actions"));
        ActionButton(buttons, "results-retry", "Run Again", retry);
        ActionButton(buttons, "results-main", "Main Menu", main);
    }

    private UiText Row(string id, string label)
    {
        var row = Panel.Add(ActionRow("results-row-" + id));
        row.Add(new UiText { Text = label, Font = new(Size: 15), Style = new() { Color = "#d5cabe" } });
        return row.Add(new UiText("results-" + id) { Font = new("monospace", 16, 600) });
    }

    public void Update(RunResult result, ProfileStore profile)
    {
        _title.Text = result.Outcome switch
        {
            RunOutcome.Completed => "RUN COMPLETED",
            RunOutcome.Wrecked => "CAR WRECKED",
            RunOutcome.Inactive => "DEFEAT · INACTIVITY",
            _ => "EARLY DEPARTURE"
        };
        var seconds = (long)result.Seconds;
        _time.Text = $"{seconds / 60:00}:{seconds % 60:00}";
        _passes.Text = result.Absolutions.ToString();
        _earned.Text = $"+{result.Earned}";
        _penalty.Text = result.Penalties == 0 ? "0" : $"−{result.Penalties}";
        _donations.Text = $"+{result.Donations}";
        _banked.Text = $"Kept    +{result.BankedReputation} reputation    +{result.BankedMoney} money";
        _totals.Text = $"Total    {profile.Current.Reputation} reputation    {profile.Current.Money} money";
        SetError(_error, profile.Warning ?? "");
    }
}
