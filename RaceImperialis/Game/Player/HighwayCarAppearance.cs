using System.Numerics;
using WolfSlop.Engine.Graphics;

namespace RaceImperialis.Game.Player;

internal sealed class HighwayCarAppearance(CarAppearance player, CarAppearance elevatedPlayer,
    CarAppearance[] traffic, CarSettings trafficSettings)
    : ICharacterAppearance
{
    private const string ContactShadow = "textures/highway/car/player-contact-shadow.png";
    private uint _shadowLayer;

    public CarSettings TrafficSettings { get; } = trafficSettings;

    public TextureCatalog AddTextures(TextureCatalog scene)
    {
        var textures = elevatedPlayer.AddTextures(player.AddTextures(scene));
        foreach (var model in traffic) textures = model.AddTextures(textures);
        var layers = textures.Layers.ToDictionary();
        for (_shadowLayer = 0; _shadowLayer < TextureCatalog.MaxLayers && layers.ContainsKey(_shadowLayer);
            _shadowLayer++) { }
        if (_shadowLayer == TextureCatalog.MaxLayers)
            throw new InvalidDataException("The player contact shadow needs one free texture layer.");
        layers.Add(_shadowLayer, ContactShadow);
        return new TextureCatalog(layers, textures.Frames.ToDictionary());
    }

    public Sprite CreateSprite(IControlledActor actor, Vector2 observer) => player.CreateSprite(actor, observer);

    public Sprite CreatePlayerSprite(CarObject actor, CameraView view)
    {
        var level = player.CreateSprite(actor, view.Position);
        var aboveCar = view.Elevation - level.Elevation;
        var sprite = aboveCar > view.Distance * MathF.Tan(21f * MathF.PI / 180f)
            ? elevatedPlayer.CreateSprite(actor, view.Position)
            : level;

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
        return sprite with
        {
            Position = view.Position + depth * (-towardCamera + cameraRight * ((leftEdge + rightEdge) * .5f)),
            AtlasOrigin = body.Position,
            Scale = new(height, height),
            Elevation = (height - 1) * .5f + .004f,
            FacingCamera = true
        };
    }

    public Sprite CreatePlayerShadow(CarObject actor) => new(actor.Transform.Position, _shadowLayer, 0)
    {
        Kind = SpriteKind.GroundPlane,
        Scale = new(actor.Settings.Width * 1.17f, actor.Settings.Length * 1.07f),
        Elevation = -.497f,
        RotationDegrees = MathF.Atan2(actor.Transform.Rotation.Y, actor.Transform.Rotation.X) * 180 / MathF.PI
    };

    public Sprite CreateTrafficSprite(HighwayTraffic.Vehicle vehicle, Vector2 observer) =>
        traffic[(vehicle.Id - 1) % traffic.Length].CreateSprite(vehicle.Car, observer);
}
