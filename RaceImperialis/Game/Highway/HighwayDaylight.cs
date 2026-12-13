using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game;

internal enum HighwayDayPhase { Day, Evening, Dusk, Night }

internal sealed record HighwayDaylight(SkyDefinition Sky, SceneLighting Lighting, Vector3 Fog)
{
    private static readonly SkyDefinition FoundrySky = new() { Texture = "textures/skyboxes/foundry-district.jpg" };
    private static readonly SkyDefinition FieldSky = new() { Texture = "textures/skyboxes/grain-district-open-horizon.jpg" };

    private static readonly HighwayDaylight Day = new(
        new() { Texture = "textures/skyboxes/capital-day.jpg" },
        new SceneLighting(
            new AmbientLight(new(.84f, .90f, 1f), .66f, new(.66f, .68f, .70f), .45f),
            Sun(.60f, 72f, new(1f, .98f, .92f), 1.10f))
        {
            SpecularIntensity = .05f,
            SpecularPower = 24f
        },
        new(.57f, .65f, .72f));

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
        Array.AsReadOnly(Enum.GetValues<HighwayDayPhase>().Select(phase => For(phase).Sky.Texture)
            .Append(FoundrySky.Texture).Append(FieldSky.Texture).ToArray());

    public static HighwayDaylight For(HighwayDayPhase phase, HighwayDistrict district)
    {
        var lighting = For(phase);
        if (district == HighwayDistrict.Residential) return lighting;

        var (tint, brightness) = phase switch
        {
            HighwayDayPhase.Day => (Vector3.One, 1f),
            HighwayDayPhase.Evening => (new Vector3(1f, .86f, .75f), .86f),
            HighwayDayPhase.Dusk => (new Vector3(1f, .69f, .77f), .58f),
            _ => (new Vector3(.60f, .73f, 1f), .30f)
        };
        return lighting with
        {
            Sky = district == HighwayDistrict.Industrial ? FoundrySky : FieldSky,
            Lighting = lighting.Lighting with { SkyTint = tint, SkyBrightness = brightness }
        };
    }

    public static HighwayDaylight For(HighwayDayPhase phase) => phase switch
    {
        HighwayDayPhase.Day => Day,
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
