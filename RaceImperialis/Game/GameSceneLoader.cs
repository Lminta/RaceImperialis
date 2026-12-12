using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

public sealed class GameSceneLoader(IAssetSource assets, RendererSettings settings, GameplaySettings? gameplay = null)
{
    private static readonly string[] TrafficModels =
    [
        "sprite-peasant-car.json",
        "sprite-peasant-sedan.json",
        "sprite-peasant-hatchback.json"
    ];

    public async Task<(GeneratedHighway Map, ICharacterAppearance Character)> LoadHighwayAsync(int seed,
        CancellationToken cancellationToken = default)
    {
        var runSettings = gameplay ?? new();
        runSettings.Validate();
        var map = await GeneratedHighway.LoadAsync(assets, settings, seed, runSettings.DayCycle, cancellationToken);
        var player = await LoadAppearance("sprite-capital-car.json", runSettings.Car);
        var elevated = await LoadAppearance("sprite-capital-car-elevated.json", runSettings.Car);
        var trafficSettings = runSettings.Traffic.CreateCarSettings(runSettings.Car);
        var traffic = await Task.WhenAll(TrafficModels.Select(model => LoadAppearance(model, trafficSettings)));
        return (map, new HighwayCarAppearance(player, elevated, traffic));

        async Task<CarAppearance> LoadAppearance(string file, CarSettings car)
        {
            var definition = await assets.ReadJsonAsync<SpriteDefinition>($"objects/highway/{file}", cancellationToken);
            return new(definition, car);
        }
    }
}
