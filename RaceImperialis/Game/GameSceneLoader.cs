using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Actors;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

public sealed class GameSceneLoader(IAssetSource assets, RendererSettings settings, GameplaySettings? gameplay = null)
{
    public async Task<(GeneratedHighway Map, ICharacterAppearance Character)> LoadHighwayAsync(int seed,
        CancellationToken cancellationToken = default)
    {
        var map = await GeneratedHighway.LoadAsync(assets, settings, seed, cancellationToken);
        var character = await assets.ReadJsonAsync<SpriteDefinition>("objects/highway/sprite-capital-car.json", cancellationToken)
            ?? throw new InvalidDataException("Player character definition is empty.");
        var peasant = await assets.ReadJsonAsync<SpriteDefinition>("objects/highway/sprite-peasant-car.json", cancellationToken)
            ?? throw new InvalidDataException("Highway traffic car definition is empty.");
        var playerSettings = (gameplay ?? new()).Car;
        var trafficSettings = HighwayTraffic.CreateCarSettings(playerSettings);
        return (map, new HighwayCarAppearance(new(character, playerSettings), new(peasant, trafficSettings), trafficSettings));
    }
}
