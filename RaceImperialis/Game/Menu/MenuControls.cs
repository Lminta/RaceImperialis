using WolfSlop.Engine.UI;

namespace RaceImperialis.Game;

internal static class MenuControls
{
    public static UiPanel Card(string id, float width, bool leftAnchored = false) => new(id)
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

    public static UiText Heading(string id, string text, float size) => new(id)
    {
        Text = text,
        Role = "heading",
        Font = new(Size: size, Weight: 700),
        Style = new() { Color = "#f5e6c4", Margin = new(0, 0, 0, 4) }
    };

    public static UiButton MenuButton(UiElement parent, string id, string text, Action click)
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

    public static UiButton ActionButton(UiElement parent, string id, string text, Action click)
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

    public static void SetError(UiText target, string message)
    {
        target.Text = message;
        target.Visible = !string.IsNullOrEmpty(message);
    }

    public static UiText ErrorText(string id) => new(id)
    {
        Wrap = true, Visible = false,
        Style = new() { Width = UiLength.Percent(1), Color = "#ffb4a8" }
    };

    public static UiPanel ActionRow(string id) => new(id)
    {
        Style = new() { Width = UiLength.Percent(1), Layout = UiLayoutMode.Row, Justify = UiJustify.SpaceBetween, Gap = 8 }
    };
}
