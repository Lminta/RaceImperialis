using System.Numerics;
using WolfSlop.Engine.World;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

// Presentation state interpreted by ExampleHud.
public enum FirstPersonViewKind { None, Cockpit }

public readonly record struct FirstPersonView(FirstPersonViewKind Kind, float WheelRotation = 0, float PendantRotation = 0);

public readonly record struct ExampleRenderFrame(
    Vector2 Position,
    Vector2 Direction,
    Vector2 Plane,
    RenderMap Map,
    float Pitch,
    float Elevation,
    Sprite? Character)
{
    public IReadOnlyList<Sprite> Traffic { get; init; } = [];
    public IReadOnlyList<Sprite> RoadsideSprites { get; init; } = [];
    public IReadOnlyList<Sprite> VehicleLamps { get; init; } = [];
    public Sprite? PlayerShadow { get; init; }
    public Sprite? Hood { get; init; }
    public Sprite? RaisedHood { get; init; }
    public IReadOnlyList<Light> DynamicLights { get; init; } = [];
    public SceneLighting? Lighting { get; init; }
    public FirstPersonView FirstPerson { get; init; }
    public float AspectRatio { get; init; } = 16f / 9;

    public static implicit operator RenderFrame(ExampleRenderFrame frame)
    {
        var sprites = new List<Sprite>(4 + frame.Traffic.Count + frame.RoadsideSprites.Count + frame.VehicleLamps.Count);
        if (frame.PlayerShadow is { } shadow) sprites.Add(shadow);
        if (frame.Character is { } character) sprites.Add(character);
        sprites.AddRange(frame.Traffic);
        sprites.AddRange(frame.RoadsideSprites);
        sprites.AddRange(frame.VehicleLamps);
        if (frame.Hood is { } hood) sprites.Add(hood);
        if (frame.RaisedHood is { } raisedHood) sprites.Add(raisedHood);
        return new(frame.Position, frame.Direction, frame.Plane, frame.Map, frame.Pitch, frame.Elevation)
        {
            DynamicSprites = sprites,
            DynamicLights = frame.DynamicLights,
            Lighting = frame.Lighting,
            ShowMinimap = true,
            CullSpritesOutsideView = false
        };
    }
}
