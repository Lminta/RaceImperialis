using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Actors;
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
        var map = await GeneratedHighway.LoadAsync(assets, settings, seed, runSettings.DayCycle, cancellationToken);
        var character = await assets.ReadJsonAsync<SpriteDefinition>("objects/highway/sprite-capital-car.json", cancellationToken)
            ?? throw new InvalidDataException("Player character definition is empty.");
        var elevated = await assets.ReadJsonAsync<SpriteDefinition>("objects/highway/sprite-capital-car-elevated.json", cancellationToken)
            ?? throw new InvalidDataException("Elevated player car definition is empty.");
        var playerSettings = runSettings.Car;
        var trafficSettings = HighwayTraffic.CreateCarSettings(playerSettings);
        var traffic = await Task.WhenAll(TrafficModels.Select(async model =>
        {
            var definition = await assets.ReadJsonAsync<SpriteDefinition>($"objects/highway/{model}", cancellationToken)
                ?? throw new InvalidDataException($"Highway traffic car definition {model} is empty.");
            return new CarAppearance(definition, trafficSettings);
        }));
        return (map, new HighwayCarAppearance(new(character, playerSettings), new(elevated, playerSettings),
            traffic, trafficSettings));
    }
}
