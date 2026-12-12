using System.ComponentModel.DataAnnotations;
using System.Text.Json;

using RaceImperialis.Game;
using WolfSlop.Engine.Graphics;

internal static class GraphicsOptionsChecks
{
    public static async Task<int> RunAsync()
    {
        var count = 0;
        void Check(bool value, string message) { count++; if (!value) throw new Exception(message); }
        var initial = new RendererSettings(640, 360, 30) { FovDegrees = 90, MaxMapWidth = 1024 };
        var directory = Path.Combine(Path.GetTempPath(), "race-preferences-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "graphics.json");
            var preferences = new GraphicsPreferences(initial, path);
            var draft = GraphicsOptions.From(initial);
            foreach (var preset in GraphicsOptions.ResolutionPresets)
            {
                Check(draft.SelectResolution(preset.Value), "A resolution preset could not be selected.");
                Check(draft.Width == preset.Width && draft.Height == preset.Height, "Resolution preset dimensions do not match.");
            }
            var lastResolution = (draft.Width, draft.Height);
            Check(!draft.SelectResolution("123x456") && (draft.Width, draft.Height) == lastResolution,
                "Free-form resolution input changed the draft.");
            draft.Width = 800; draft.Height = 600; draft.TargetFPS = 75;
            draft.MaxAnisotropy = 8; draft.ColumnInterlaceFactor = 3;
            draft.FovDegrees = 110; draft.RenderDistance = 80; draft.FogStartDistance = 55;
            initial.Apply(draft.ToRendererSettings(initial));
            await preferences.SaveAsync();
            var restored = new RendererSettings(1920, 1080, 60) { MaxMapWidth = 1024 };
            await new GraphicsPreferences(restored, path).LoadAsync();
            Check(restored.Width == 800 && restored.Height == 600 && restored.TargetFPS == 75, "Saved display settings were lost.");
            Check(restored.MaxAnisotropy == 8 && restored.ColumnInterlaceFactor == 3 && restored.FovDegrees == 110,
                "Saved filtering, columns, or FOV were lost.");
            Check(restored.RenderDistance == 80 && restored.FogStartDistance == 55 && restored.MaxMapWidth == 1024,
                "Saved distances or map capacities were lost.");
            Check(preferences.Defaults.Width == 640 && preferences.Defaults.TargetFPS == 30, "Defaults changed when settings were applied.");
            preferences.Defaults.Width = 900;
            Check(preferences.Defaults.Width == 640, "Editing a default draft changed the saved defaults.");

            foreach (var invalidate in new Action<GraphicsOptions>[] {
                value => value.Width = 0, value => value.Height = 5000, value => value.TargetFPS = 0,
                value => value.MaxAnisotropy = 17, value => value.ColumnInterlaceFactor = 4,
                value => value.FovDegrees = float.NaN, value => value.RenderDistance = 0,
                value => value.FogStartDistance = value.RenderDistance })
            {
                var invalid = GraphicsOptions.From(restored); invalidate(invalid);
                try { invalid.ToRendererSettings(); throw new Exception("Invalid graphics draft was accepted."); }
                catch (ValidationException) { count++; }
            }
            await File.WriteAllTextAsync(path, "not JSON");
            await preferences.LoadAsync();
            Check(initial.Width == 800, "Malformed saved settings replaced active settings.");
            await File.WriteAllTextAsync(path, JsonSerializer.Serialize(new GraphicsOptions(), JsonSerializerOptions.Web));
            await preferences.LoadAsync();
            Check(initial.Width == 800, "Invalid saved values replaced active settings.");

            await File.WriteAllTextAsync(path, """{"targetFPS":120,"columnInterlaceFactor":2}""");
            await preferences.LoadAsync();
            Check(initial.Width == 640 && initial.TargetFPS == 120 && initial.ColumnInterlaceFactor == 2,
                "An older graphics file did not retain the shipped defaults for omitted options.");

            var longDistance = GraphicsOptions.From(initial);
            longDistance.RenderDistance = 200;
            longDistance.FogStartDistance = 175;
            initial.Apply(longDistance.ToRendererSettings(initial));
            Check(initial.RenderDistance == GeneratedHighway.MaxRenderDistance && initial.FogStartDistance < initial.RenderDistance,
                "Graphics options exceeded the streamed highway's draw distance.");

            var secondWriter = new RendererSettings(800, 600, 75);
            await Task.WhenAll(preferences.SaveAsync(), new GraphicsPreferences(secondWriter, path).SaveAsync());
            await new GraphicsPreferences(restored, path).LoadAsync();
            Check((restored.Width, restored.Height, restored.TargetFPS) is (640, 360, 120) or (800, 600, 75) &&
                !Directory.EnumerateFiles(directory, "*.tmp").Any(),
                "Concurrent preference writes left partial settings or a temporary file.");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
        return count;
    }

}
