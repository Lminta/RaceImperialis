using WolfSlop.Engine.Sdl.Graphics;
using WolfSlop.Engine.Sdl.UI;

internal abstract class NativeSmokeTest(SdlSceneRenderer renderer, SdlUiRenderer ui)
{
    private readonly string _artifacts = Path.Combine(Directory.GetCurrentDirectory(), "artifacts", "native-" + renderer.Driver);

    public virtual float FrameMilliseconds => 1000f / 60;
    protected SdlSceneRenderer Renderer { get; } = renderer;
    protected string Driver => Renderer.Driver;

    public abstract void BeforeFrame(Wolf game, int frames);
    public abstract bool AfterFrame(Wolf game, int frames);

    protected void Capture(string name, bool validateWorld = true) =>
        Renderer.SaveScreenshot(Path.Combine(_artifacts, name + ".png"), ui.Bitmap, validateWorld);
}
