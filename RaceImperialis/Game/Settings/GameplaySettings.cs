using WolfSlop.Engine.Actors;

namespace RaceImperialis.Game;

public sealed record GameplaySettings
{
    internal const float KilometersPerHourPerBlockPerSecond = CarSettings.MetersPerBlock * 3.6f;

    public CarSettings Car { get; init; } = new()
    {
        Length = 5.26f / CarSettings.MetersPerBlock,
        Width = 2.04f / CarSettings.MetersPerBlock,
        Height = 1.48f / CarSettings.MetersPerBlock,
        Wheelbase = 3.02f / CarSettings.MetersPerBlock
    };
    public CameraShakeSettings CameraShake { get; init; } = new();
    public HighwayTrafficSettings Traffic { get; init; } = new();
    public DayCycleSettings DayCycle { get; init; } = new();
    public RunDefinition Run { get; init; } = new();
    public InactivitySettings Inactivity { get; init; } = new();
    public AbsolutionSettings Absolution { get; init; } = new();
    public DurabilitySettings Durability { get; init; } = new();
    public SettlementSettings Settlement { get; init; } = new();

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

        static bool Positive(double n) => double.IsFinite(n) && n > 0;
        static bool Fraction(double n) => n is >= 0 and <= 1;
        if (Run == null || !Positive(Run.DurationSeconds))
            throw new InvalidDataException("Run duration must be finite and positive.");
        if (Inactivity == null || !Positive(Inactivity.TimeoutSeconds) || !Positive(Inactivity.DisplacementMeters) ||
            !double.IsFinite(Inactivity.WarningSeconds) || Inactivity.WarningSeconds < 0 ||
            Inactivity.WarningSeconds > Inactivity.TimeoutSeconds)
            throw new InvalidDataException("Inactivity needs positive time and distance, with warning inside the timeout.");
        if (Absolution == null || Absolution.BaseReputation < 1 || !Positive(Absolution.SpeedBonusStepKph) ||
            !Fraction(Absolution.DonationChance) || Absolution.MinimumDonation < 1 ||
            Absolution.MaximumDonation < Absolution.MinimumDonation || Absolution.MaximumDonation == int.MaxValue)
            throw new InvalidDataException("Invalid absolution rewards, donation probability or donation range.");
        if (Durability == null || !Positive(Durability.Maximum) || !Positive(Durability.FatalImpactKph) ||
            !(Durability.MinimumImpactKph >= 0 && Durability.MinimumImpactKph < Durability.FatalImpactKph) ||
            !Fraction(Durability.MaximumHandlingPenalty) || !Positive(Durability.CivilianPenaltyStepKph))
            throw new InvalidDataException("Invalid durability, impact thresholds or handling and collision penalties.");
        if (Settlement == null || !Fraction(Settlement.EarlyExitReputation) || !Fraction(Settlement.DefeatReputation) ||
            !Fraction(Settlement.EarlyExitMoney) || !Fraction(Settlement.DefeatMoney))
            throw new InvalidDataException("Settlement fractions must be between zero and one.");
    }
}
