using System.Text.Json;

namespace NekoPlayer;

internal sealed record AudioPreferences
{
    internal static string FilePath =>
        Path.Combine(Path.GetDirectoryName(PlaybackSettings.FilePath)!, "audio.json");

    public int Volume { get; init; } = 100;
    public bool Muted { get; init; }

    internal static AudioPreferences Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(FilePath))
            return new();
        try
        {
            var stored = JsonSerializer.Deserialize<AudioPreferences>(File.ReadAllText(FilePath))
                ?? throw new InvalidDataException("音量配置为空。");
            if (stored.Volume is < 0 or > 100)
                throw new InvalidDataException("音量配置超出范围。");
            return stored;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            warning = $"读取音量设置失败。{error.Message}";
            return new();
        }
    }

    internal void Save() => SettingsFile.Replace(FilePath, JsonSerializer.Serialize(this));
}
