using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game.Player;

internal sealed class HighwayCarAppearance(CarAppearance player, CarAppearance elevatedPlayer,
    CarAppearance[] traffic)
    : ICharacterAppearance
{
    private const string ContactShadow = "textures/highway/car/player-contact-shadow.png";
    private const string Hood = "textures/highway/car/capital-car-hood.png";
    private uint _shadowLayer;
    private uint _hoodLayer;

    public TextureCatalog AddTextures(TextureCatalog scene)
    {
        var textures = elevatedPlayer.AddTextures(player.AddTextures(scene));
        foreach (var model in traffic) textures = model.AddTextures(textures);
        var layers = textures.Layers.ToDictionary();
        _shadowLayer = AddTexture(ContactShadow);
        _hoodLayer = AddTexture(Hood);
        return new TextureCatalog(layers, textures.Frames.ToDictionary());

        uint AddTexture(string path)
        {
            uint layer = 0;
            while (layer < TextureCatalog.MaxLayers && layers.ContainsKey(layer)) layer++;
            if (layer == TextureCatalog.MaxLayers)
                throw new InvalidDataException($"{path} needs one free texture layer.");
            layers.Add(layer, path);
            return layer;
        }
    }

    public Sprite CreateSprite(IControlledActor actor, Vector2 observer) => player.CreateSprite(actor, observer);

    public static CameraView CockpitView(CarObject actor)
    {
        var pose = actor.Transform;
        var right = new Vector2(pose.Rotation.Y, -pose.Rotation.X);
        var eye = pose.Position - pose.Rotation * (actor.Settings.Length * .10f) - right * (actor.Settings.Width * .17f);
        return new(eye, MathF.Min(.67f, actor.Settings.Height * 1.03f) - .5f, 0);
    }

    public Sprite CreatePlayerHood(CarObject actor)
    {
        var pose = actor.Transform;
        var settings = actor.Settings;
        var hoodLength = settings.Length * .49f;
        var center = pose.Position + pose.Rotation * ((settings.Length - hoodLength) * .5f);
        return new(center, _hoodLayer, 0)
        {
            Kind = SpriteKind.GroundPlane,
            Scale = new(settings.Width, hoodLength),
            Elevation = MathF.Min(.52f, settings.Height * .78f) - .5f,
            RotationDegrees = MathF.Atan2(pose.Rotation.Y, pose.Rotation.X) * 180 / MathF.PI
        };
    }

    public Sprite CreatePlayerSprite(CarObject actor, CameraView view, bool runningLights, bool highBeam, out Sprite? lamps)
    {
        var level = player.CreateSprite(actor, view.Position);
        var aboveCar = view.Elevation - level.Elevation;
        var appearance = aboveCar > view.Distance * MathF.Tan(21f * MathF.PI / 180f) ? elevatedPlayer : player;
        var sprite = appearance == player ? level : appearance.CreateSprite(actor, view.Position);

        var body = actor.Transform;
        var settings = actor.Settings;
        var towardCamera = Vector2.Normalize(view.Position - body.Position);
        var forward = Vector2.Normalize(body.Rotation);
        var side = new Vector2(-forward.Y, forward.X);
        var cameraRight = new Vector2(-towardCamera.Y, towardCamera.X);
        var along = MathF.Abs(Vector2.Dot(towardCamera, forward));
        var across = MathF.Abs(Vector2.Dot(towardCamera, side));
        var halfTrack = settings.Width * .42f;
        var halfWheelbase = settings.Wheelbase * .5f;
        var depthLimit = view.Distance * .65f;
        var depth = MathF.Max(view.Distance - (halfWheelbase * along + halfTrack * across), depthLimit);

        var leftEdge = float.PositiveInfinity;
        var rightEdge = float.NegativeInfinity;
        for (var axle = -1; axle <= 1; axle += 2)
        for (var wheelSide = -1; wheelSide <= 1; wheelSide += 2)
        {
            var wheel = axle * halfWheelbase * forward + wheelSide * halfTrack * side;
            var bodyCorner = (axle * settings.Length * forward + wheelSide * settings.Width * side) * .5f;
            // Use the axle depth for each corner so the bumper overhang doesn't inflate the art.
            var cornerDepth = MathF.Max(view.Distance - Vector2.Dot(wheel, towardCamera), depthLimit);
            var edge = Vector2.Dot(bodyCorner, cameraRight) / cornerDepth;
            leftEdge = MathF.Min(leftEdge, edge);
            rightEdge = MathF.Max(rightEdge, edge);
        }

        // Keep the tire line on the ground and fit the art to the chassis as seen by the camera.
        var art = sprite.Atlas!.Frames[sprite.ViewFrame(view.Position)];
        var height = (rightEdge - leftEdge) * depth * (art.Height / (float)art.Width);
        sprite = sprite with
        {
            Position = view.Position + depth * (-towardCamera + cameraRight * ((leftEdge + rightEdge) * .5f)),
            AtlasOrigin = body.Position,
            Scale = new(height, height),
            Elevation = (height - 1) * .5f + .004f,
            FacingCamera = true
        };
        lamps = appearance.LampOverlay(sprite, view.Position, runningLights, actor.Controller.Braking > 0, highBeam);
        return sprite;
    }

    public Sprite CreatePlayerShadow(CarObject actor) => new(actor.Transform.Position, _shadowLayer, 0)
    {
        Kind = SpriteKind.GroundPlane,
        Scale = new(actor.Settings.Width * 1.17f, actor.Settings.Length * 1.07f),
        Elevation = -.497f,
        RotationDegrees = MathF.Atan2(actor.Transform.Rotation.Y, actor.Transform.Rotation.X) * 180 / MathF.PI
    };

    public Sprite CreateTrafficSprite(HighwayTraffic.Vehicle vehicle, Vector2 observer, bool runningLights, out Sprite? lamps)
    {
        var appearance = traffic[(int)vehicle.Model];
        var sprite = appearance.CreateSprite(vehicle.Car, observer);
        lamps = appearance.LampOverlay(sprite, observer, runningLights, vehicle.Car.Controller.Braking > 0);
        return sprite;
    }

    public Sprite CreateParkedCarSprite(ParkedCivilian car) => traffic[(int)car.Model].CreateSprite(car.Position, car.Heading)
        with { SwapRedBlue = car.AlternatePaint };
}
