namespace RaceImperialis.Game;

public sealed record RunDefinition
{
    public double DurationSeconds { get; init; } = 75;

    // Order is the tie-breaker. A wreck or blockade on the last tick takes priority.
    internal IRunCondition[] CreateConditions(InactivitySettings inactivity, double startMeters)
    {
        List<IRunCondition> conditions = [new WreckCondition()];
        if (inactivity.Enabled) conditions.Add(new InactivityCondition(inactivity, startMeters));
        conditions.Add(new DurationCondition(this));
        return conditions.ToArray();
    }
}

public sealed record InactivitySettings
{
    public bool Enabled { get; init; } = true;
    public double TimeoutSeconds { get; init; } = 15;
    public double DisplacementMeters { get; init; } = 20;
    public double WarningSeconds { get; init; } = 5;
}

public sealed record AbsolutionSettings
{
    public int BaseReputation { get; init; } = 5;
    public double SpeedBonusStepKph { get; init; } = 10;
    public double DonationChance { get; init; } = .25;
    public int MinimumDonation { get; init; } = 5;
    public int MaximumDonation { get; init; } = 15;
}

public sealed record DurabilitySettings
{
    public double Maximum { get; init; } = 100;
    public double MinimumImpactKph { get; init; } = 10;
    public double FatalImpactKph { get; init; } = 250;
    public double MaximumHandlingPenalty { get; init; } = .15;
    public double CivilianPenaltyStepKph { get; init; } = 10;
}

public sealed record SettlementSettings
{
    public double EarlyExitReputation { get; init; } = .5;
    public double DefeatReputation { get; init; }
    public double EarlyExitMoney { get; init; } = 1;
    public double DefeatMoney { get; init; } = 1;
}
