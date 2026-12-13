namespace RaceImperialis.Game;

internal readonly record struct CivilianOvertaken(int VehicleId, double SpeedDifferenceKph);
internal readonly record struct CivilianAbsolved(int VehicleId, int Reputation, int Donation);

internal sealed class RewardSystem(AbsolutionSettings settings, Random random)
{
    public int Absolutions { get; private set; }
    public int Earned { get; private set; }
    public int Penalties { get; private set; }
    public int Money { get; private set; }
    public int Reputation => Earned - Penalties;

    public event Action<CivilianAbsolved>? Absolved;
    public event Action<int>? ReputationChanged;
    public event Action<int>? DonationReceived;

    public void Overtake(CivilianOvertaken pass)
    {
        var reward = settings.BaseReputation + (int)(pass.SpeedDifferenceKph / settings.SpeedBonusStepKph);
        var donation = random.NextDouble() < settings.DonationChance
            ? random.Next(settings.MinimumDonation, settings.MaximumDonation + 1) : 0;
        Absolutions++;
        Earned += reward;
        Money += donation;
        ReputationChanged?.Invoke(reward);
        if (donation > 0) DonationReceived?.Invoke(donation);
        Absolved?.Invoke(new(pass.VehicleId, reward, donation));
    }

    public void Penalize(VehicleImpacted impact)
    {
        if (impact.Penalty == 0) return;
        Penalties += impact.Penalty;
        ReputationChanged?.Invoke(-impact.Penalty);
    }
}
