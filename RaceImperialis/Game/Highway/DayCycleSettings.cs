namespace RaceImperialis.Game;

public sealed record DayCycleSettings
{
    public double DaySeconds { get; init; } = 75;
    public double EveningSeconds { get; init; } = 75;
    public double DuskSeconds { get; init; } = 55;
    public double TimeScale { get; init; } = 1;

    public void Validate()
    {
        if (!double.IsFinite(DaySeconds) || DaySeconds <= 0 ||
            !double.IsFinite(EveningSeconds) || EveningSeconds <= 0 ||
            !double.IsFinite(DuskSeconds) || DuskSeconds <= 0 ||
            !double.IsFinite(TimeScale) || TimeScale < 0)
            throw new InvalidDataException("Day cycle durations must be finite and positive, and timeScale must be finite and nonnegative.");
    }
}
