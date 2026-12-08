using System.Text.Json;

namespace NekoPlayer;

internal sealed class PlaybackQueue(string persistenceFile)
{
    private readonly List<string> files = new();
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    internal IReadOnlyList<string> Files => files;
    internal bool Visible { get; set; } = true;

    internal int IndexOf(string? path) => files.FindIndex(item => PathComparer.Equals(item, path));

    internal bool Add(string path)
    {
        if (IndexOf(path) >= 0)
            return false;
        files.Add(path);
        return true;
    }

    internal void RemoveAt(int index) => files.RemoveAt(index);

    internal void Clear() => files.Clear();

    internal void Load()
    {
        if (!File.Exists(persistenceFile))
            return;
        var stored = JsonSerializer.Deserialize<SavedQueue>(File.ReadAllText(persistenceFile))
            ?? throw new InvalidDataException("播放列表为空。");
        if (stored.Files is null || stored.Files.Any(path => string.IsNullOrWhiteSpace(path) ||
            !Path.IsPathFullyQualified(path)))
            throw new InvalidDataException("播放列表包含无效的文件路径。");
        files.Clear();
        foreach (string path in stored.Files)
            Add(path);
        Visible = stored.Visible;
    }

    internal void Save() => SettingsFile.Replace(persistenceFile, JsonSerializer.Serialize(new SavedQueue(files, Visible)));

    private sealed record SavedQueue(List<string> Files, bool Visible);
}
