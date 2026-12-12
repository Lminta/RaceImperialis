using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game.Player;

public sealed class CarAppearance : ICharacterAppearance
{
    private readonly SpriteDefinition _definition;
    private readonly CarSettings _settings;
    public uint FirstLayer { get; private set; }

    public CarAppearance(SpriteDefinition definition, CarSettings settings)
    {
        if (string.IsNullOrWhiteSpace(definition.Texture) ||
            definition.Atlas is not { Directions: >= 1, Frames.Length: > 0 } atlas ||
            atlas.Directions != atlas.Frames.Length ||
            atlas.Frames.Any(frame => frame.Width <= 0 || frame.Height <= 0))
            throw new InvalidDataException("Car character needs a texture and one frame per directional view.");
        _definition = definition;
        _settings = settings;
    }

    public TextureCatalog AddTextures(TextureCatalog scene)
    {
        var atlas = _definition.Atlas!;
        var directions = (uint)atlas.Directions;
        var layers = scene.Layers.ToDictionary();
        var frames = scene.Frames.ToDictionary();
        uint first = 0;
        while (first + directions <= TextureCatalog.MaxLayers &&
            Enumerable.Range(0, atlas.Directions).Any(i => layers.ContainsKey(first + (uint)i))) first++;
        if (first + directions > TextureCatalog.MaxLayers)
            throw new InvalidDataException($"Scene needs {directions} free layers for the car.");
        FirstLayer = first;
        for (uint i = 0; i < directions; i++)
        {
            layers.Add(first + i, _definition.Texture);
            frames.Add(first + i, atlas.Frames[i]);
        }
        return new TextureCatalog(layers, frames);
    }

    public Sprite CreateSprite(IControlledActor actor, Vector2 observer)
    {
        var body = actor.Transform;
        var heading = MathF.Atan2(body.Rotation.Y, body.Rotation.X);
        // Preserve each directional frame's natural pixel aspect ratio instead of
        // stretching or squishing the car horizontally into a fixed aspect box.
        var front = _definition.Atlas!.Frames[0];
        var height = MathF.Min(_settings.Height, _settings.Width * front.Height / front.Width);
        return new Sprite(body.Position, FirstLayer, 0)
        {
            Scale = new(height, height), Elevation = (height - 1) * .5f - .005f,
            Atlas = _definition.Atlas, RotationDegrees = heading * 180 / MathF.PI, FacingCamera = false
        };
    }
}
