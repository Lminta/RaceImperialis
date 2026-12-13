namespace RaceImperialis.Game;

public sealed record HighwayTrafficSettings
{
    public int VehiclesPerDirection { get; init; } = 14;
    public int MinimumCruiseKph { get; init; } = 64;
    public int MaximumCruiseKph { get; init; } = 96;
    public float SpawnSpacing { get; init; } = 21;
    public float HornInfluence { get; init; } = 1;
    public float WreckImpactKph { get; init; } = 125;
    public float WallWreckImpactKph { get; init; } = 45;

    public void Validate()
    {
        if (VehiclesPerDirection is < 0 or > 64 || MinimumCruiseKph <= 0 ||
            MaximumCruiseKph < MinimumCruiseKph || MaximumCruiseKph == int.MaxValue ||
            !float.IsFinite(SpawnSpacing) || SpawnSpacing <= 0)
            throw new InvalidDataException("Traffic needs 0 to 64 vehicles per direction, positive cruise speeds in order, and positive spawn spacing.");
        if (!float.IsFinite(HornInfluence) || HornInfluence < 0)
            throw new InvalidDataException("Traffic horn influence must be finite and nonnegative.");
        if (!float.IsFinite(WreckImpactKph) || WreckImpactKph <= 0)
            throw new InvalidDataException("Traffic wreck impact speed must be finite and positive.");
        if (!float.IsFinite(WallWreckImpactKph) || WallWreckImpactKph <= 0)
            throw new InvalidDataException("Traffic wall wreck impact speed must be finite and positive.");
    }

    internal CarSettings CreateCarSettings(CarSettings player)
    {
        var maxSpeed = MathF.Min(MaximumCruiseKph / GameplaySettings.KilometersPerHourPerBlockPerSecond, player.Asphalt.MaxForwardSpeed * .9f);
        return player with
        {
            Length = 4.69f / CarSettings.MetersPerBlock,
            Width = 1.80f / CarSettings.MetersPerBlock,
            Height = 1.42f / CarSettings.MetersPerBlock,
            Wheelbase = 2.74f / CarSettings.MetersPerBlock,
            Asphalt = player.Asphalt with
            {
                MaxForwardSpeed = maxSpeed,
                MaxReverseSpeed = MathF.Min(player.Asphalt.MaxReverseSpeed, maxSpeed * .5f),
                Acceleration = 4,
                BrakeDeceleration = 7
            }
        };
    }
}
