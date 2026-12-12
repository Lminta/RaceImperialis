namespace RaceImperialis.Game;

internal sealed class HighwayDayCycle(DayCycleSettings settings)
{
    private TransitionTunnel? _pending;
    private TransitionTunnel? _completed;
    private long? _lastWindowSection;
    private int _direction;
    private double _phaseStartedAt;

    public HighwayDayPhase Phase { get; private set; } = HighwayDayPhase.Day;

    public bool Update(double drivingSeconds, float travelY, long firstSection, HighwayRoute route)
    {
        var windowDirection = _lastWindowSection is { } last ? firstSection.CompareTo(last) : 0;
        _lastWindowSection = firstSection;
        if (Phase == HighwayDayPhase.Night || settings.TimeScale == 0) return false;

        var duration = Phase switch
        {
            HighwayDayPhase.Day => settings.DaySeconds,
            HighwayDayPhase.Evening => settings.EveningSeconds,
            _ => settings.DuskSeconds
        };
        if ((drivingSeconds - _phaseStartedAt) * settings.TimeScale < duration) return false;
        if (CanTransition(firstSection)) return true;

        // A rebase confirms the car has headed away from the tunnel or passed the window
        // where the sky can safely change. Reserve another tunnel in the direction of travel.
        if (_pending == null || windowDirection != 0 &&
            (windowDirection != _direction || _pending.Value.FirstSection.CompareTo(firstSection) != _direction))
        {
            _direction = windowDirection != 0 ? windowDirection : travelY < 0 ? -1 : 1;
            _pending = route.ReserveTransitionTunnel(firstSection, _direction, _completed);
        }
        return false;
    }

    public bool CanTransition(long firstSection) => _pending is { } tunnel && tunnel.FirstSection == firstSection;

    public void Complete(double drivingSeconds)
    {
        Phase = Phase switch
        {
            HighwayDayPhase.Day => HighwayDayPhase.Evening,
            HighwayDayPhase.Evening => HighwayDayPhase.Dusk,
            _ => HighwayDayPhase.Night
        };
        _phaseStartedAt = drivingSeconds;
        _completed = _pending;
        _pending = null;
    }
}
