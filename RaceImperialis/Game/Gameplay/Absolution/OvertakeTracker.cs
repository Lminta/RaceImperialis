using System.Numerics;

namespace RaceImperialis.Game;

/// <summary>Watch the player's rear bumper cross a gate attached to each civilian's front bumper.</summary>
internal sealed class OvertakeTracker
{
    private readonly record struct Pass(Vector2 Previous, bool Awarded);
    private readonly Dictionary<int, Pass> _passes = [];
    private static readonly DirectedGate Clearance = new(Vector2.Zero, Vector2.UnitY,
        2 * GeneratedHighway.MaxLanes * GeneratedHighway.LaneWidth);

    public event Action<CivilianOvertaken>? Overtaken;

    public void Forget(int id) => _passes.Remove(id);

    public void Observe(GeneratedHighway road, CarObject player, HighwayTraffic.Vehicle vehicle)
    {
        var civilian = vehicle.Car;
        var position = player.Transform.Position;
        var other = civilian.Transform.Position;
        var sign = vehicle.Driver.DirectionSign;
        var gap = (position.Y - other.Y) * sign;
        if (Math.Abs(gap) > 6 || player.Transform.Rotation.Y * sign <= 0 ||
            player.Controller.SignedSpeed < 0 || player.Controller.Velocity.Y * sign < 0)
        {
            Cancel(vehicle.Id);
            return;
        }

        // Compare lateral offsets on the same road band, so a bend doesn't look like a lane change.
        var ramp = vehicle.Driver.UsesRamp;
        var band = road.TrafficRoadAt(position.Y, sign, ramp);
        var otherBand = road.TrafficRoadAt(other.Y, sign, ramp);
        var across = (position.X - band.Center) / band.WidthScale;
        var otherAcross = (other.X - otherBand.Center) / otherBand.WidthScale;
        // A pass may use the far side of a painted median. Solid dividers and separated
        // ramps break the encounter until the player comes up behind the civilian again.
        var connected = road.ConnectedAcrossRoad(position.Y, position.X, band.Center + otherAcross * band.WidthScale);
        var clearance = (player.Settings.Length + civilian.Settings.Length) * .5f;
        var relativeSpeed = sign * (player.Controller.Velocity.Y - civilian.Controller.Velocity.Y);
        Observe(vehicle.Id, new(across - otherAcross, gap * otherBand.WidthScale), clearance,
            connected, relativeSpeed * otherBand.WidthScale * GameplaySettings.KilometersPerHourPerBlockPerSecond);
    }

    internal void Observe(int id, Vector2 relative, float clearance, bool connected, double speedDifferenceKph)
    {
        var tracked = _passes.TryGetValue(id, out var pass);
        if (pass.Awarded) return;
        if (!connected)
        {
            _passes.Remove(id);
            return;
        }
        if (!tracked && relative.Y >= 0) return;
        var rear = relative - new Vector2(0, clearance);
        var completed = tracked && speedDifferenceKph > 0 && Clearance.Crossed(pass.Previous, rear) != null;
        _passes[id] = new(rear, completed);
        if (completed) Overtaken?.Invoke(new(id, speedDifferenceKph));
    }

    private void Cancel(int id)
    {
        if (_passes.TryGetValue(id, out var pass) && !pass.Awarded) _passes.Remove(id);
    }
}
