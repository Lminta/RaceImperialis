using WolfSlop.Engine.Actors;

namespace RaceImperialis.Game;

public sealed record GameplaySettings
{
    internal const float KilometersPerHourPerBlockPerSecond = CarSettings.MetersPerBlock * 3.6f;

    public CarSettings Car { get; init; } = new()
    {
        Length = 4.81f / CarSettings.MetersPerBlock,
        Width = 1.92f / CarSettings.MetersPerBlock,
        Height = 1.40f / CarSettings.MetersPerBlock,
        Wheelbase = 2.72f / CarSettings.MetersPerBlock
    };
    public CameraShakeSettings CameraShake { get; init; } = new();
    public HighwayTrafficSettings Traffic { get; init; } = new();
    public DayCycleSettings DayCycle { get; init; } = new();
    public void Validate()
    {
        if (Car == null) throw new InvalidDataException("Gameplay settings need a car configuration.");
        Car.Validate();
        if (Traffic == null) throw new InvalidDataException("Gameplay settings need a traffic configuration.");
        Traffic.Validate();
        if (CameraShake == null) throw new InvalidDataException("Gameplay settings need a camera shake configuration.");
        CameraShake.Validate();
        if (DayCycle == null) throw new InvalidDataException("Gameplay settings need a day cycle configuration.");
        DayCycle.Validate();
    }
}
