namespace RaceImperialis.Game;

internal enum RunOutcome { Completed, Inactive, Wrecked, EarlyExit }

internal sealed record RunResult(RunOutcome Outcome, double Seconds, int Absolutions, int Earned,
    int Penalties, int Donations, int BankedReputation, int BankedMoney);

internal static class RunSettlement
{
    public static RunResult Calculate(RunOutcome outcome, double seconds, RewardSystem rewards, SettlementSettings settings)
    {
        var (rep, money) = outcome switch
        {
            RunOutcome.Completed => (1d, 1d),
            RunOutcome.EarlyExit => (settings.EarlyExitReputation, settings.EarlyExitMoney),
            _ => (settings.DefeatReputation, settings.DefeatMoney)
        };
        return new(outcome, seconds, rewards.Absolutions, rewards.Earned, rewards.Penalties, rewards.Money,
            (int)(Math.Max(0, rewards.Reputation) * rep), (int)(rewards.Money * money));
    }
}
