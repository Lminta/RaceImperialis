namespace RaceImperialis.Game;

/// <summary>One timed drive. The scene owns physics ticks and stops supplying them while paused.</summary>
internal sealed class RunSession
{
    private readonly GameplaySettings _settings;
    private readonly IRunCondition[] _conditions;
    private readonly InactivityCondition? _inactivity;
    private long _ticks;

    public double Seconds => Math.Min(_ticks / (double)GameScene.TicksPerSecond, _settings.Run.DurationSeconds);
    public double FuelFraction => (_settings.Run.DurationSeconds - Seconds) / _settings.Run.DurationSeconds;
    public double? WarningSeconds => _inactivity?.WarningSeconds;
    public OvertakeTracker Passes { get; } = new();
    public VehicleDurability Durability { get; }
    public RewardSystem Rewards { get; }
    public RunResult? Result { get; private set; }
    public event Action<RunResult>? RunEnded;
    public event Action<bool>? InactivityWarning;

    public RunSession(GameplaySettings settings, int seed, double startMeters)
    {
        _settings = settings;
        Rewards = new(settings.Absolution, new Random(unchecked(seed * 397 ^ 0x3a94b1f)));
        Durability = new(settings.Durability);
        Passes.Overtaken += Rewards.Overtake;
        Durability.Impacted += Rewards.Penalize;
        _conditions = settings.Run.CreateConditions(settings.Inactivity, startMeters);
        _inactivity = _conditions.OfType<InactivityCondition>().SingleOrDefault();
    }

    public void Impact(int? civilianId, float speed)
    {
        if (Result == null)
            Durability.Impact(civilianId, speed * GameplaySettings.KilometersPerHourPerBlockPerSecond, Seconds);
    }

    public void Retire(int civilianId)
    {
        Passes.Forget(civilianId);
        Durability.Forget(civilianId);
    }

    public void Tick(double highwayMeters)
    {
        if (Result != null) return;
        _ticks++;
        var state = new RunState(Seconds, highwayMeters, Durability.Remaining);
        var warning = WarningSeconds.HasValue;
        // Evaluate defeats first, including collisions on the final active tick.
        foreach (var condition in _conditions)
        {
            if (condition.Evaluate(state) is not { } outcome) continue;
            Finish(outcome);
            return;
        }
        if (warning != WarningSeconds.HasValue) InactivityWarning?.Invoke(!warning);
    }

    public void ExitEarly() => Finish(RunOutcome.EarlyExit);

    private void Finish(RunOutcome outcome)
    {
        if (Result != null) return;
        Result = RunSettlement.Calculate(outcome, Seconds, Rewards, _settings.Settlement);
        RunEnded?.Invoke(Result);
    }
}
