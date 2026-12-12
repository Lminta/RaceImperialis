using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

public sealed class GameSceneLoader(IAssetSource assets, RendererSettings settings, GameplaySettings? gameplay = null)
{
    private static readonly string[] TrafficModels =
    [
        "peasant-car",
        "peasant-sedan",
        "peasant-hatchback"
    ];

    public async Task<(GeneratedHighway Map, ICharacterAppearance Character)> LoadHighwayAsync(int seed,
        CancellationToken cancellationToken = default)
    {
        var runSettings = gameplay ?? new();
        runSettings.Validate();
        var map = await GeneratedHighway.LoadAsync(assets, settings, seed, runSettings.DayCycle, cancellationToken);
        var player = await LoadAppearance("capital-car", runSettings.Car);
        var elevated = await LoadAppearance("capital-car-elevated", runSettings.Car);
        var trafficSettings = runSettings.Traffic.CreateCarSettings(runSettings.Car);
        var traffic = await Task.WhenAll(TrafficModels.Select(model => LoadAppearance(model, trafficSettings)));
        return (map, new HighwayCarAppearance(player, elevated, traffic));

        async Task<CarAppearance> LoadAppearance(string model, CarSettings car)
        {
            var definition = await assets.ReadJsonAsync<SpriteDefinition>($"objects/highway/sprite-{model}.json", cancellationToken);
            return new(definition, car, $"textures/highway/car/{model}-lamps.png");
        }
    }
}
