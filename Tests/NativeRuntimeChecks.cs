using System.Security.Cryptography;
using System.Text.Json;
using SkiaSharp;
using WolfSlop.Engine.Assets;
using WolfSlop.Engine.Sdl.UI;
using WolfSlop.Engine.UI;

internal static class NativeRuntimeChecks
{
    public static int Run(string root)
    {
        var count = 0;
        void Check(bool value, string message) { count++; if (!value) throw new Exception(message); }
        var assets = new DirectoryAssetSource(Path.Combine(root, "RaceImperialis", "Content"));
        using (var wave = assets.Open("sounds/mud-mid-1.wav"))
            Check(RaceImperialis.Audio.SfxClipLevels.MudGain(wave) > 1, "Native mud playback lost its level compensation.");
        Check(File.Exists(Path.Combine(root, "RaceImperialis", "Content", RaceImperialis.Game.NativeMenu.MainBackgroundSource)),
            "Main menu background artwork is missing.");
        using (var cached = new SdlUiRenderer(new ImageAssets()))
        {
            var node = new UiRenderNode { Id = "image", Kind = "image", Width = 4, Height = 4,
                Transform = UiMatrix.Identity, Source = "split" };
            void Draw(UiRenderNode image) => cached.Render(new(1, 20, 20, [image], null, null));
            Draw(node);
            Check(cached.Bitmap.GetPixel(0, 0).Red == 255 && cached.Bitmap.GetPixel(3, 0).Green == 255,
                "Scaled UI image lost its source colors.");
            Draw(node with { SourceRect = new(.5f, 0, .5f, 1), Width = 2 });
            Check(cached.Bitmap.GetPixel(0, 0).Green == 255 && cached.Bitmap.GetPixel(2, 0).Alpha == 0,
                "Scaled UI image cache retained a stale crop or size.");
            Draw(node with { Source = "blue" });
            Check(cached.Bitmap.GetPixel(0, 0).Blue == 255, "Scaled UI image cache retained a stale source.");

            var dynamicBitmap = new SKBitmap(new SKImageInfo(4, 4, SKColorType.Rgba8888, SKAlphaType.Premul));
            dynamicBitmap.Erase(SKColors.Yellow);
            cached.SetDynamicImage("dynamic://test", dynamicBitmap);
            Draw(node with { Source = "dynamic://test" });
            Check(cached.Bitmap.GetPixel(0, 0).Red == 255 && cached.Bitmap.GetPixel(0, 0).Green == 255 && cached.Bitmap.GetPixel(0, 0).Blue == 0,
                "Dynamic UI image did not render.");
            var updatedDynamic = new SKBitmap(new SKImageInfo(4, 4, SKColorType.Rgba8888, SKAlphaType.Premul));
            updatedDynamic.Erase(SKColors.Cyan);
            cached.SetDynamicImage("dynamic://test", updatedDynamic);
            Draw(node with { Source = "dynamic://test" });
            Check(cached.Bitmap.GetPixel(0, 0).Red == 0 && cached.Bitmap.GetPixel(0, 0).Green == 255 && cached.Bitmap.GetPixel(0, 0).Blue == 255,
                "Updated dynamic UI image retained stale pixels.");
            cached.SetDynamicImage("dynamic://test", null);
        }

        var shaders = Path.Combine(root, "Engine", "WolfSlop.Engine.Sdl", "Shaders");
        var manifest = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(shaders, "Compiled", "sources.json")))!;
        foreach (var (file, hash) in manifest)
            Check(Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(File.ReadAllText(Path.Combine(shaders, file)).Replace("\r\n", "\n")))) == hash,
                $"Shader '{file}' changed without regenerating native binaries.");
        return count;
    }

    private sealed class ImageAssets : IAssetSource
    {
        public Stream Open(string path)
        {
            using var bitmap = new SKBitmap(8, 8);
            using (var canvas = new SKCanvas(bitmap))
            {
                canvas.Clear(path == "blue" ? SKColors.Blue : SKColors.Red);
                if (path == "split")
                {
                    using var paint = new SKPaint { Color = SKColors.Lime };
                    canvas.DrawRect(4, 0, 4, 8, paint);
                }
            }
            using var image = SKImage.FromBitmap(bitmap);
            using var encoded = image.Encode(SKEncodedImageFormat.Png, 100);
            return new MemoryStream(encoded.ToArray());
        }
    }
}
