using System.Numerics;
using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

internal sealed class RunHud
{
    private readonly UiPanel _root;
    private readonly UiText _reputation, _donations, _condition, _warning, _reward, _impact;
    private readonly UiProgressBar _durability;
    private readonly RunSession _run;
    private double _rewardUntil, _impactUntil;
    private Vector2 _viewport;

    public RunHud(UiDocument document, RunSession run)
    {
        _run = run;
        _root = document.Root.Add(new UiPanel("run-hud")
        {
            Style = new()
            {
                Anchor = new(.5f, 0), Pivot = new(.5f, 0), TransformOrigin = new(.5f, 0),
                Position = new(0, 8), Layout = UiLayoutMode.Column, Alignment = UiAlignment.Center, Gap = 4
            }
        });
        var strip = _root.Add(new UiPanel("run-instruments")
        {
            Style = new()
            {
                Layout = UiLayoutMode.Row, Alignment = UiAlignment.Center, Padding = new(15, 0),
                Background = "#100f0fea", BorderColor = "#ad894f", BorderWidth = 1, CornerRadius = 5
            }
        });
        _reputation = Instrument("run-rep", "REPUTATION");
        _donations = Instrument("run-donations", "DONATIONS");

        var health = _root.Add(new UiPanel("run-health")
        {
            Style = new() { Layout = UiLayoutMode.Row, Alignment = UiAlignment.Center, Gap = 10,
                Background = "#120f10dd", Padding = new(10, 3), CornerRadius = 3 }
        });
        _condition = health.Add(new UiText("run-condition") { Font = new(Size: 11, Weight: 700) });
        _durability = health.Add(new UiProgressBar("run-durability")
        {
            Label = "Durability", Style = new() { Width = 116, Height = 6, Background = "#523c34" }
        });
        _warning = Notice("run-warning", true);
        _impact = Notice("run-impact", true);
        _reward = Notice("run-reward", false);

        run.Rewards.Absolved += pass =>
        {
            _reward.Text = $"ABSOLVED   +{pass.Reputation} REP" + (pass.Donation > 0 ? $"    ·    +{pass.Donation} DONATION" : "");
            _rewardUntil = run.Seconds + 1.65;
        };
        run.Durability.Impacted += hit =>
        {
            _impact.Text = $"IMPACT   −{Math.Ceiling(hit.Damage)} DURABILITY" +
                (hit.Penalty > 0 ? $"    ·    −{hit.Penalty} REP" : "");
            _impactUntil = run.Seconds + 1.3;
        };

        UiText Instrument(string id, string label)
        {
            var group = strip.Add(new UiPanel(id + "-group")
            {
                Style = new() { Width = 120, Layout = UiLayoutMode.Column, Alignment = UiAlignment.Center }
            });
            group.Add(new UiText(id + "-label") { Text = label, Font = new(Size: 11, Weight: 700),
                Style = new() { Color = "#d9b67c" } });
            return group.Add(new UiText(id) { Font = new("monospace", 18, 700) });
        }

        UiText Notice(string id, bool alert) => _root.Add(new UiText(id)
        {
            Visible = false, Font = new(Size: 15, Weight: 700),
            Style = new() { Color = alert ? "#ffe3d6" : "#ffe0a0", Padding = new(10, 4),
                Background = alert ? "#601c18ec" : "#23180fe8", CornerRadius = 3 }
        });
    }

    public void Update(Vector2 viewport, bool visible)
    {
        _root.Visible = visible;
        if (!visible) return;
        if (_viewport != viewport)
        {
            _viewport = viewport;
            _root.Style = _root.Style with { Scale = new(Math.Clamp(Math.Min(viewport.X / 950, viewport.Y / 650), .72f, 1.5f)) };
        }
        _reputation.Text = _run.Rewards.Reputation.ToString();
        _donations.Text = _run.Rewards.Money.ToString();
        _durability.Value = (float)_run.Durability.Fraction;
        _condition.Text = $"DURABILITY  {Math.Ceiling(_durability.Value * 100)}%";
        var color = _durability.Value <= .25f ? "#ff8066" : "#efcf96";
        if (_condition.Style.Color != color) _condition.Style = _condition.Style with { Color = color };
        _warning.Visible = _run.WarningSeconds.HasValue;
        if (_run.WarningSeconds is { } left) _warning.Text = $"KEEP MOVING   {Math.Ceiling(left)}";
        _reward.Visible = _run.Seconds < _rewardUntil;
        _impact.Visible = _run.Seconds < _impactUntil;
    }
}
