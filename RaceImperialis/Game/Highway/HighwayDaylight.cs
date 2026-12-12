using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

internal enum HighwayDayPhase { Evening, Dusk, Night }

internal sealed record HighwayDaylight(SkyDefinition Sky, SceneLighting Lighting, Vector3 Fog)
{
    private static readonly HighwayDaylight Evening = new(
        new() { Texture = "textures/skyboxes/capital-evening.jpg" },
        new SceneLighting(
            new AmbientLight(new(.77f, .82f, .90f), .54f, new(.66f, .68f, .70f), .45f),
            Sun(.67f, 43f, new(1f, .89f, .72f), .94f))
        {
            SpecularIntensity = .04f,
            SpecularPower = 24f
        },
        new(.50f, .46f, .43f));

    private static readonly HighwayDaylight Dusk = new(
        new() { Texture = "textures/skyboxes/capital-dusk.jpg" },
        new SceneLighting(
            new AmbientLight(new(.66f, .71f, .89f), .40f, new(.58f, .60f, .68f), .40f),
            Sun(.80f, 19f, new(1f, .57f, .32f), .76f))
        {
            SpecularIntensity = .03f,
            SpecularPower = 24f
        },
        new(.34f, .24f, .28f));

    private static readonly HighwayDaylight Night = new(
        new() { Texture = "textures/skyboxes/capital-night.jpg" },
        new SceneLighting(new AmbientLight(new(.51f, .61f, .86f), .25f, new(.58f, .62f, .72f), .18f))
        {
            SpecularIntensity = .04f,
            SpecularPower = 24f
        },
        new(.12f, .14f, .19f));

    public static IReadOnlyList<string> SkyTextures { get; } =
        Array.AsReadOnly(new[] { Evening.Sky.Texture, Dusk.Sky.Texture, Night.Sky.Texture });

    public static HighwayDaylight For(HighwayDayPhase phase) => phase switch
    {
        HighwayDayPhase.Evening => Evening,
        HighwayDayPhase.Dusk => Dusk,
        HighwayDayPhase.Night => Night,
        _ => throw new ArgumentOutOfRangeException(nameof(phase))
    };

    private static DirectionalLight Sun(float panoramaPosition, float altitudeDegrees, Vector3 color, float intensity)
    {
        var azimuth = (panoramaPosition - .5f) * MathF.Tau;
        var altitude = altitudeDegrees * MathF.PI / 180f;
        var horizontal = MathF.Cos(altitude);
        return new(new(-MathF.Cos(azimuth) * horizontal, -MathF.Sin(azimuth) * horizontal, -MathF.Sin(altitude)),
            color, intensity, CastShadows: true, SkyVisibleOnly: true);
    }
}
