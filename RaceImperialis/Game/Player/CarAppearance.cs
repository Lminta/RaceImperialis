using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game.Player;

public sealed class CarAppearance : ICharacterAppearance
{
    private readonly SpriteDefinition _definition;
    private readonly CarSettings _settings;
    private readonly string? _lampTexture;
    private uint? _lampLayer;
    private readonly Dictionary<VehicleDamageStage, uint> _damageLayers = [];
    internal sealed record DamageVariant(string Texture, SpriteAtlas Atlas);
    internal IReadOnlyDictionary<VehicleDamageStage, DamageVariant> DamageVariants { get; init; } =
        new Dictionary<VehicleDamageStage, DamageVariant>();
    public uint FirstLayer { get; private set; }

    public CarAppearance(SpriteDefinition definition, CarSettings settings, string? lampTexture = null)
    {
        if (string.IsNullOrWhiteSpace(definition.Texture) ||
            definition.Atlas is not { Directions: >= 1, Frames.Length: > 0 } atlas ||
            atlas.Directions != atlas.Frames.Length ||
            atlas.Frames.Any(frame => frame.Width <= 0 || frame.Height <= 0))
            throw new InvalidDataException("Car character needs a texture and one frame per directional view.");
        _definition = definition;
        _settings = settings;
        _lampTexture = lampTexture;
    }

    public TextureCatalog AddTextures(TextureCatalog scene)
    {
        var atlas = _definition.Atlas!;
        var layers = scene.Layers.ToDictionary();
        var frames = scene.Frames.ToDictionary();
        FirstLayer = AddAtlas(_definition.Texture!, atlas);
        _lampLayer = _lampTexture == null ? null : AddAtlas(_lampTexture, atlas);
        _damageLayers.Clear();
        foreach (var (stage, variant) in DamageVariants)
        {
            if (variant.Atlas.Directions != atlas.Directions || variant.Atlas.Frames.Length != atlas.Directions ||
                variant.Atlas.Frames.Any(frame => frame.Width <= 0 || frame.Height <= 0))
                throw new InvalidDataException($"Invalid directional frames for {variant.Texture}.");
            _damageLayers.Add(stage, AddAtlas(variant.Texture, variant.Atlas));
        }
        return new TextureCatalog(layers, frames);

        uint AddAtlas(string texture, SpriteAtlas atlas)
        {
            var directions = (uint)atlas.Directions;
            uint first = 0;
            while (first + directions <= TextureCatalog.MaxLayers &&
                Enumerable.Range(0, atlas.Directions).Any(i => layers.ContainsKey(first + (uint)i))) first++;
            if (first + directions > TextureCatalog.MaxLayers)
                throw new InvalidDataException($"Scene needs {directions} free layers for {texture}.");
            for (uint i = 0; i < directions; i++)
            {
                layers.Add(first + i, texture);
                frames.Add(first + i, atlas.Frames[i]);
            }
            return first;
        }
    }

    internal Sprite ApplyDamage(Sprite body, VehicleDamageStage stage) =>
        _damageLayers.TryGetValue(stage, out var layer)
            ? body with { TextureLayer = layer, Atlas = DamageVariants[stage].Atlas }
            : body;

    internal Sprite? LampOverlay(Sprite body, Vector2 observer, bool runningLights, bool braking, bool highBeam = false)
    {
        if (_lampLayer is not { } layer || (!runningLights && !braking && !highBeam)) return null;
        var view = body.ViewFrame(observer);
        // The 16-view lamp art shows front lenses in the first and last quadrants, and rear lenses in between.
        var rear = view is > 4 and < 12;
        if (view is 4 or 12 || !(runningLights || (rear ? braking : highBeam))) return null;
        var brightness = rear && !braking ? .45f : 1f;
        return body with { TextureLayer = layer, Emissive = brightness };
    }

    public Sprite CreateSprite(IControlledActor actor, Vector2 observer)
    {
        var body = actor.Transform;
        var heading = MathF.Atan2(body.Rotation.Y, body.Rotation.X) * 180 / MathF.PI;
        return CreateSprite(body.Position, heading);
    }

    internal Sprite CreateSprite(Vector2 position, float heading)
    {
        // Preserve each directional frame's natural pixel aspect ratio instead of
        // stretching or squishing the car horizontally into a fixed aspect box.
        var front = _definition.Atlas!.Frames[0];
        var height = MathF.Min(_settings.Height, _settings.Width * front.Height / front.Width);
        return new Sprite(position, FirstLayer, 0)
        {
            Scale = new(height, height), Elevation = (height - 1) * .5f - .005f,
            Atlas = _definition.Atlas, RotationDegrees = heading, FacingCamera = false
        };
    }
}
