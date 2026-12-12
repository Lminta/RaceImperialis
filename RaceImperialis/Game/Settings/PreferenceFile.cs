using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RaceImperialis.Game;

internal sealed class PreferenceFile(string path, string category)
{
    private readonly string _path = Path.GetFullPath(path);

    public async Task LoadAsync<T>(T defaults, Action<T> apply) where T : class
    {
        try
        {
            await using var stream = File.Open(_path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var options = JsonSerializerOptions.Web;
            var saved = await JsonSerializer.DeserializeAsync<JsonObject>(stream, options).ConfigureAwait(false);
            if (saved == null) return;

            // Older files can omit options that were added after they were saved.
            var merged = JsonSerializer.SerializeToNode(defaults, options)!.AsObject();
            foreach (var (name, value) in saved)
                merged[name] = value?.DeepClone();
            if (merged.Deserialize<T>(options) is { } settings)
                apply(settings);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            // No saved preferences yet.
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or
            ValidationException or ArgumentException or InvalidDataException)
        {
            Console.WriteLine($"[{category}] Saved preferences unavailable. Using current settings.");
        }
    }

    public async Task SaveAsync<T>(T settings)
    {
        var directory = Path.GetDirectoryName(_path)!;
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Path.GetFileName(_path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                bufferSize: 4096, useAsync: true))
                await JsonSerializer.SerializeAsync(stream, settings, JsonSerializerOptions.Web).ConfigureAwait(false);
            File.Move(temporary, _path, overwrite: true);
        }
        catch
        {
            // Preserve the save error if cleanup also fails.
            try { File.Delete(temporary); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }
}
