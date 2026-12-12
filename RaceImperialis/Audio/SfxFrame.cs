using System.Numerics;
using System.Text.Json.Serialization;

namespace RaceImperialis.Audio;

[JsonConverter(typeof(JsonStringEnumConverter<SfxCue>))]
public enum SfxCue { EngineIdle, EngineLoad, Brakes, ImpactHard, ImpactMetal, ImpactWood, ImpactRubber, ImpactCar, MudSlow, MudMid, MudHigh, Horn }

public readonly record struct CarSfxState(int Id, Vector2 Position, float Speed, float MaxSpeed,
    float Throttle, float Acceleration, float Braking, bool OnMud = false, float MudMaxSpeed = 8);
public readonly record struct SfxImpact(int SourceId, Vector2 Position, string Material, float Speed);
public readonly record struct SfxFrame(Vector2 ListenerPosition, Vector2 ListenerForward,
    IReadOnlyList<CarSfxState> Cars, IReadOnlyList<SfxImpact> Impacts,
    bool Active, float Seconds)
{
    public Vector2? HornPosition { get; init; }
}
