using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game.Player;

internal sealed class HighwayCarAppearance(CarAppearance player, CarAppearance traffic, CarSettings trafficSettings)
    : ICharacterAppearance
{
    public CarSettings TrafficSettings { get; } = trafficSettings;

    public TextureCatalog AddTextures(TextureCatalog scene) => traffic.AddTextures(player.AddTextures(scene));

    public Sprite CreateSprite(IControlledActor actor, Vector2 observer) => player.CreateSprite(actor, observer);

    public Sprite CreateTrafficSprite(CarObject actor, Vector2 observer) => traffic.CreateSprite(actor, observer);
}
