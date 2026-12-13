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
        var damageAtlases = await assets.ReadJsonAsync<Dictionary<string, SpriteAtlas>>(
            "objects/highway/damage-atlases.json", cancellationToken);
        var player = await LoadAppearance("capital-car", runSettings.Car, isPlayer: true);
        var elevated = await LoadAppearance("capital-car-elevated", runSettings.Car, isPlayer: true);
        var trafficSettings = runSettings.Traffic.CreateCarSettings(runSettings.Car);
        var traffic = await Task.WhenAll(TrafficModels.Select(model => LoadAppearance(model, trafficSettings)));
        return (map, new HighwayCarAppearance(player, elevated, traffic));

        async Task<CarAppearance> LoadAppearance(string model, CarSettings car, bool isPlayer = false)
        {
            var definition = await assets.ReadJsonAsync<SpriteDefinition>($"objects/highway/sprite-{model}.json", cancellationToken);
            var variants = new Dictionary<VehicleDamageStage, CarAppearance.DamageVariant>
            {
                [VehicleDamageStage.Wrecked] = LoadDamage("wrecked")
            };
            if (isPlayer)
            {
                variants.Add(VehicleDamageStage.Slight, LoadDamage("slight"));
                variants.Add(VehicleDamageStage.Heavy, LoadDamage("heavy"));
            }
            return new(definition, car, $"textures/highway/car/{model}-lamps.png") { DamageVariants = variants };

            CarAppearance.DamageVariant LoadDamage(string stage)
            {
                var key = $"{model}-atlas-{stage}";
                if (!damageAtlases.TryGetValue(key, out var atlas))
                    throw new InvalidDataException($"Missing damage atlas {key}.");
                return new($"textures/highway/damage/{key}.png", atlas);
            }
        }
    }
}
