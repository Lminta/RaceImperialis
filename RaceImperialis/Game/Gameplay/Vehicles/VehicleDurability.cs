using WolfSlop.Engine.Input;

namespace RaceImperialis.Game;

internal readonly record struct VehicleImpacted(int? CivilianId, double SpeedKph, double Damage, int Penalty);

internal enum VehicleDamageStage { Good, Slight, Heavy, Wrecked }

internal sealed class VehicleDurability(DurabilitySettings settings)
{
    // Treat a scrape as one impact at its peak speed, even across adjacent wall cells.
    private readonly Dictionary<int, (double Time, double Peak)> _contacts = [];
    public double Remaining { get; private set; } = settings.Maximum;
    public double Fraction => Remaining / settings.Maximum;
    public VehicleDamageStage Stage => Fraction switch
    {
        <= 0 => VehicleDamageStage.Wrecked,
        <= .30 => VehicleDamageStage.Heavy,
        <= .75 => VehicleDamageStage.Slight,
        _ => VehicleDamageStage.Good
    };
    public float SteeringFactor => (float)(1 - settings.MaximumHandlingPenalty * (1 - Fraction));
    public event Action<VehicleImpacted>? Impacted;
    public event Action<double>? DurabilityChanged;

    public void Forget(int civilianId) => _contacts.Remove(civilianId);

    public void Impact(int? civilianId, double speedKph, double seconds)
    {
        var key = civilianId ?? 0; // Traffic IDs start at one.
        var previous = _contacts.TryGetValue(key, out var last) && seconds - last.Time < .25 ? last.Peak : 0;
        var excess = Math.Max(0, speedKph - settings.MinimumImpactKph);
        _contacts[key] = (seconds, Math.Max(previous, excess));
        if (excess <= previous) return;

        var fatal = settings.FatalImpactKph - settings.MinimumImpactKph;
        var damage = Math.Min(Remaining, settings.Maximum * ((excess - previous) / fatal));
        var penalty = civilianId == null ? 0 :
            (int)(excess / settings.CivilianPenaltyStepKph) - (int)(previous / settings.CivilianPenaltyStepKph);
        Remaining = excess >= fatal ? 0 : Remaining - damage;
        Impacted?.Invoke(new(civilianId, speedKph, damage, penalty));
        DurabilityChanged?.Invoke(Remaining);
    }
}

internal sealed class DrivingInput(IKeyboardInput source) : IKeyboardInput, ISteeringInput
{
    public VehicleDurability? Durability { get; set; }
    public KeyState KeyState => source.KeyState;
    public bool ConsumeJump() => source.ConsumeJump();
    public bool ConsumeViewToggle() => source.ConsumeViewToggle();
    public bool ConsumeAction() => source.ConsumeAction();

    public float Steering
    {
        get
        {
            var keys = source.KeyState;
            var steering = source is ISteeringInput analog ? Math.Clamp(analog.Steering, -1, 1) :
                (keys.StrafeLeft || keys.Left ? 1 : 0) - (keys.StrafeRight || keys.Right ? 1 : 0);
            return steering * (Durability?.SteeringFactor ?? 1);
        }
    }
}
