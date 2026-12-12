using System.Numerics;
using SDL3;
using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.Input;

internal readonly record struct PresentationArea(Vector2 Origin, Vector2 Size)
{
    public static PresentationArea Read(nint window, SdlSceneRenderer renderer)
    {
        SDL.GetWindowSize(window, out var logicalWidth, out var logicalHeight);
        SDL.GetWindowSizeInPixels(window, out var width, out var height);
        var bounds = renderer.GetPresentationBounds(width, height);
        var toLogical = new Vector2((float)logicalWidth / Math.Max(1, width), (float)logicalHeight / Math.Max(1, height));
        return new(new Vector2(bounds.X, bounds.Y) * toLogical,
            Vector2.Max(Vector2.One, new Vector2(bounds.W, bounds.H) * toLogical));
    }

    public Vector2 Pointer(float x, float y) => new Vector2(x, y) - Origin;
    public bool Contains(Vector2 point) => point.X >= 0 && point.Y >= 0 && point.X < Size.X && point.Y < Size.Y;
}

internal static class NativeInput
{
    public static bool Poll(Wolf game, SdlInput input, PresentationArea area, bool syntheticDriving)
    {
        while (SDL.PollEvent(out var e))
        {
            var type = (SDL.EventType)e.Type;
            if (type is SDL.EventType.Quit or SDL.EventType.WindowCloseRequested) return false;
            if (syntheticDriving) continue;
            if (type is SDL.EventType.WindowFocusLost or SDL.EventType.WindowMinimized)
            {
                game.OnWindowFocusLost();
                continue;
            }
            if (type == SDL.EventType.KeyDown)
            {
                if (!e.Key.Repeat && e.Key.Scancode == SDL.Scancode.Escape) game.HandleEscape();
                else if (!e.Key.Repeat && e.Key.Scancode == SDL.Scancode.R && !game.MenuOpen) game.Restart();
            }

            if (input.Captured)
            {
                input.Handle(e);
                continue;
            }

            var ui = game.Document.Input;
            switch (type)
            {
                case SDL.EventType.KeyDown:
                    if (e.Key.Scancode == SDL.Scancode.Up) ui.MoveFocus(backwards: true);
                    else if (e.Key.Scancode == SDL.Scancode.Down) ui.MoveFocus(backwards: false);
                    else if (MenuKey(e.Key.Scancode) is { } key)
                        ui.KeyDown(key, (e.Key.Mod & SDL.Keymod.Shift) != 0, e.Key.Repeat);
                    break;
                case SDL.EventType.MouseButtonDown:
                    var down = area.Pointer(e.Button.X, e.Button.Y);
                    if (area.Contains(down)) ui.PointerDown(down);
                    break;
                case SDL.EventType.MouseButtonUp:
                    ui.PointerUp(area.Pointer(e.Button.X, e.Button.Y));
                    break;
                case SDL.EventType.MouseMotion:
                    ui.PointerMove(area.Pointer(e.Motion.X, e.Motion.Y));
                    break;
                case SDL.EventType.MouseWheel:
                    var wheel = area.Pointer(e.Wheel.MouseX, e.Wheel.MouseY);
                    if (area.Contains(wheel)) ui.Wheel(wheel, -e.Wheel.Y * 32);
                    break;
            }
        }
        return true;
    }

    private static string? MenuKey(SDL.Scancode scan) => scan switch
    {
        SDL.Scancode.Tab => "Tab",
        SDL.Scancode.Return => "Enter",
        SDL.Scancode.Space => " ",
        SDL.Scancode.Left => "ArrowLeft",
        SDL.Scancode.Right => "ArrowRight",
        SDL.Scancode.Home => "Home",
        SDL.Scancode.End => "End",
        _ => null
    };
}
