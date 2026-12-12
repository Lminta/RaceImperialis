using System.Globalization;
using System.Numerics;
using RaceImperialis.Audio;
using WolfSlop.Engine.UI;
using static RaceImperialis.Game.MenuControls;

namespace RaceImperialis.Game;

internal sealed class AudioMenu
{
    private const float CardWidth = 480;

    private readonly AudioPreferences _preferences;
    private readonly Action<SoundSettings> _apply;
    private readonly Action _back;
    private readonly UiText _error;
    private readonly UiSlider _masterSlider, _musicSlider, _sfxSlider;
    private readonly UiText _masterValue, _musicValue, _sfxValue;
    private AudioOptions _draft;
    private bool _suppressSliderEvents;

    public UiPanel Panel { get; }

    public AudioMenu(AudioPreferences preferences, Action<SoundSettings> apply, Action back)
    {
        _preferences = preferences;
        _apply = apply;
        _back = back;
        _draft = AudioOptions.From(preferences.Current);
        Panel = Card("audio-panel", CardWidth);
        Panel.Add(Heading("audio-title", "Music & Sound", 24));
        (_masterSlider, _masterValue) = VolumeControl(Panel, "audio-master", "Master volume", value =>
        {
            _draft.MasterVolume = value;
            Preview();
        });
        (_musicSlider, _musicValue) = VolumeControl(Panel, "audio-music", "Music volume", value =>
        {
            _draft.MusicVolume = value;
            Preview();
        });
        (_sfxSlider, _sfxValue) = VolumeControl(Panel, "audio-sfx", "Sound effects", value =>
        {
            _draft.SfxVolume = value;
            Preview();
        });
        _error = Panel.Add(ErrorText("audio-error"));
        var actions = Panel.Add(ActionRow("audio-actions"));
        ActionButton(actions, "audio-defaults", "Defaults", () =>
        {
            Edit(_preferences.Defaults);
            Preview();
        });
        ActionButton(actions, "audio-cancel", "Cancel", Cancel);
        ActionButton(actions, "audio-apply", "Apply", Apply);
    }

    public void Open() => Edit(AudioOptions.From(_preferences.Current));

    public void Cancel()
    {
        _apply(_preferences.Current);
        _back();
    }

    public void Resize(Vector2 viewport)
    {
        var compact = viewport.Y < 500;
        Panel.Style = Panel.Style with
        {
            Width = MathF.Min(CardWidth, MathF.Max(280, viewport.X - 32)),
            Padding = compact ? new(16, 12) : new(24, 22),
            Gap = compact ? 8 : 14
        };
    }

    private void Edit(AudioOptions options)
    {
        _draft = options;
        SetError(_error, "");
        SyncAudioSliders();
    }

    private void Apply()
    {
        try
        {
            var next = _draft.ApplyTo(_preferences.Current);
            _apply(next);
            _preferences.SaveAndApplyAsync(next).GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            SetError(_error, ex.Message);
            return;
        }
        _back();
    }

    private void Preview()
    {
        try
        {
            _apply(_draft.ApplyTo(_preferences.Current));
            SetError(_error, "");
        }
        catch (Exception ex) { SetError(_error, ex.Message); }
    }

    private void SyncAudioSliders()
    {
        _suppressSliderEvents = true;
        try
        {
            _masterSlider.Value = _draft.MasterVolume;
            _musicSlider.Value = _draft.MusicVolume;
            _sfxSlider.Value = _draft.SfxVolume;
            _masterValue.Text = Percent(_draft.MasterVolume);
            _musicValue.Text = Percent(_draft.MusicVolume);
            _sfxValue.Text = Percent(_draft.SfxVolume);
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

    private static string Percent(float value) =>
        Math.Clamp((int)MathF.Round(value * 100), 0, 100).ToString(CultureInfo.InvariantCulture) + "%";
}
