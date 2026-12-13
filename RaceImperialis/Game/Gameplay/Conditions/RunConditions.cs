namespace RaceImperialis.Game;

internal readonly record struct RunState(double Seconds, double HighwayMeters, double Durability);

internal interface IRunCondition
{
    RunOutcome? Evaluate(RunState state);
}

internal sealed class DurationCondition(RunDefinition definition) : IRunCondition
{
    public RunOutcome? Evaluate(RunState state) =>
        state.Seconds >= definition.DurationSeconds ? RunOutcome.Completed : null;
}

internal sealed class WreckCondition : IRunCondition
{
    public RunOutcome? Evaluate(RunState state) => state.Durability <= 0 ? RunOutcome.Wrecked : null;
}

internal sealed class InactivityCondition(InactivitySettings settings, double startMeters) : IRunCondition
{
    private double _anchor = startMeters;
    private double _lastMovement;
    public double? WarningSeconds { get; private set; }

    public RunOutcome? Evaluate(RunState state)
    {
        // Net displacement from the anchor excludes circling and rocking in place.
        if (Math.Abs(state.HighwayMeters - _anchor) >= settings.DisplacementMeters)
        {
            _anchor = state.HighwayMeters;
            _lastMovement = state.Seconds;
        }
        var remaining = settings.TimeoutSeconds - (state.Seconds - _lastMovement);
        WarningSeconds = remaining <= settings.WarningSeconds ? Math.Max(0, remaining) : null;
        return remaining <= 0 ? RunOutcome.Inactive : null;
    }
}
