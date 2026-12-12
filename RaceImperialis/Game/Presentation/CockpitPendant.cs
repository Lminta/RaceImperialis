namespace RaceImperialis.Game;

internal sealed class CockpitPendant
{
    private const float MaxAngle = .28f;
    private const float NaturalFrequency = 7f;
    private const float Damping = 4.8f;
    private const float MaxStepSeconds = 1f / 120;
    private float _angularVelocity;

    public float Angle { get; private set; }

    public void Update(float rightwardAcceleration, float seconds)
    {
        // Soften the strongest arcade cornering forces to keep the swing within the windshield.
        var restAngle = .24f * (2 / MathF.PI) * MathF.Atan(rightwardAcceleration / 3f);
        while (seconds > 0)
        {
            var step = MathF.Min(seconds, MaxStepSeconds);
            _angularVelocity += ((restAngle - Angle) * NaturalFrequency * NaturalFrequency - Damping * _angularVelocity) * step;
            var nextAngle = Angle + _angularVelocity * step;
            Angle = Math.Clamp(nextAngle, -MaxAngle, MaxAngle);
            if (Angle != nextAngle) _angularVelocity = 0;
            seconds -= step;
        }
    }
}
