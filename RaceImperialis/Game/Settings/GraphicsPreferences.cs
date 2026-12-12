using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

public sealed class GraphicsPreferences(RendererSettings settings, string path)
{
    private readonly PreferenceFile _file = new(path, "GRAPHICS");
    private readonly RendererSettings _defaults = GraphicsOptions.From(settings).ToRendererSettings(settings);

    public GraphicsOptions Defaults => GraphicsOptions.From(_defaults);

    public Task LoadAsync() => _file.LoadAsync(Defaults, saved => settings.Apply(saved.ToRendererSettings(settings)));

    public Task SaveAsync() => _file.SaveAsync(GraphicsOptions.From(settings));
}
