using System.ComponentModel;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NekoPlayer;

internal enum PlayerAction
{
    TogglePlayback, PreviousFrame, NextFrame, Backward, Forward,
    VolumeUp, VolumeDown, Mute, Open, FullScreen, Playlist, PreviousFile, NextFile,
    BackwardAlternate, ForwardAlternate, VolumeUpAlternate, VolumeDownAlternate
}

internal sealed class PlaybackSettings
{
    internal static readonly (PlayerAction Action, string Label, Keys DefaultKey)[] Actions =
    [
        (PlayerAction.TogglePlayback, "播放 / 暂停", Keys.Space),
        (PlayerAction.PreviousFrame, "向后逐帧", Keys.D),
        (PlayerAction.NextFrame, "向前逐帧", Keys.F),
        (PlayerAction.Backward, "向后跳转", Keys.E),
        (PlayerAction.BackwardAlternate, "向后跳转（备用键）", Keys.Left),
        (PlayerAction.Forward, "向前跳转", Keys.R),
        (PlayerAction.ForwardAlternate, "向前跳转（备用键）", Keys.Right),
        (PlayerAction.VolumeUp, "增大音量", Keys.W),
        (PlayerAction.VolumeUpAlternate, "增大音量（备用键）", Keys.Up),
        (PlayerAction.VolumeDown, "减小音量", Keys.S),
        (PlayerAction.VolumeDownAlternate, "减小音量（备用键）", Keys.Down),
        (PlayerAction.Mute, "静音 / 取消静音", Keys.M),
        (PlayerAction.Open, "打开文件", Keys.Control | Keys.O),
        (PlayerAction.FullScreen, "全屏 / 退出全屏", Keys.F11),
        (PlayerAction.Playlist, "显示 / 隐藏播放列表", Keys.F6),
        (PlayerAction.PreviousFile, "播放上一个文件", Keys.PageUp),
        (PlayerAction.NextFile, "播放下一个文件", Keys.PageDown)
    ];

    private static readonly KeysConverter KeyConverter = new();
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new ShortcutJsonConverter(), new JsonStringEnumConverter(allowIntegerValues: false) }
    };

    internal static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "neko-player", "settings.json");

    public decimal SeekSeconds { get; set; } = 5;
    public int VolumeStep { get; set; } = 5;
    public int FrameStep { get; set; } = 1;
    public bool FrameCacheEnabled { get; set; } = true;
    [JsonPropertyName("FrameCacheSize")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? LegacyFrameCacheSize { get; set; }
    public ThemeId Theme { get; set; } = ThemeId.Violet;
    public Dictionary<PlayerAction, Keys> Shortcuts { get; set; } =
        Actions.ToDictionary(action => action.Action, action => action.DefaultKey);

    internal static PlaybackSettings Load(out string? warning)
    {
        warning = null;
        if (!File.Exists(FilePath))
            return new();

        try
        {
            var settings = JsonSerializer.Deserialize<PlaybackSettings>(File.ReadAllText(FilePath), Json)
                ?? throw new InvalidDataException("配置为空。");
            if (settings.Shortcuts is null)
                throw new InvalidDataException("快捷键配置为空。");
            if (settings.LegacyFrameCacheSize == 0)
                settings.FrameCacheEnabled = false;
            settings.LegacyFrameCacheSize = null;
            foreach (var (action, _, defaultKey) in Actions)
            {
                if (!settings.Shortcuts.ContainsKey(action))
                    settings.Shortcuts.Add(action, settings.Shortcuts.ContainsValue(defaultKey) ? Keys.None : defaultKey);
            }
            settings.Validate();
            return settings;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            warning = $"读取设置失败，已使用默认设置。{error.Message}";
            return new();
        }
    }

    internal void Save()
    {
        Validate();
        SettingsFile.Replace(FilePath, JsonSerializer.Serialize(this, Json));
    }

    internal void Validate()
    {
        if (SeekSeconds is < 0.01m or > 3600 || VolumeStep is < 1 or > 100 || FrameStep is < 1 or > 120)
            throw new InvalidDataException("步进量超出范围。");
        if (!Enum.IsDefined(Theme))
            throw new InvalidDataException("外观主题无效。");
        var assigned = new HashSet<Keys>();
        foreach (var (action, label, _) in Actions)
        {
            if (!Shortcuts.TryGetValue(action, out Keys key) || !IsValidKey(key))
                throw new InvalidDataException($"「{label}」的快捷键无效。");
            if (key != Keys.None && !assigned.Add(key))
                throw new InvalidDataException($"快捷键 {DescribeKey(key)} 已指定给其他操作。");
        }
    }

    internal static PlayerAction PrimaryAction(PlayerAction action) => action switch
    {
        PlayerAction.BackwardAlternate => PlayerAction.Backward,
        PlayerAction.ForwardAlternate => PlayerAction.Forward,
        PlayerAction.VolumeUpAlternate => PlayerAction.VolumeUp,
        PlayerAction.VolumeDownAlternate => PlayerAction.VolumeDown,
        _ => action
    };

    internal static string DescribeKey(Keys key) => key == Keys.None
        ? "" : KeyConverter.ConvertToInvariantString(key) ?? key.ToString();

    internal static Keys ParseKey(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return Keys.None;
        try
        {
            if (KeyConverter.ConvertFrom(null, CultureInfo.InvariantCulture, text) is Keys key && IsValidKey(key))
                return key;
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException)
        {
            throw new InvalidDataException($"无法识别快捷键「{text}」。");
        }
        throw new InvalidDataException($"无法识别快捷键「{text}」。");
    }

    private static bool IsValidKey(Keys shortcut)
    {
        if (shortcut == Keys.None)
            return true;
        Keys key = shortcut & Keys.KeyCode;
        return (shortcut & ~(Keys.KeyCode | Keys.Control | Keys.Shift | Keys.Alt)) == 0
            && Enum.IsDefined(key)
            && key is not (Keys.None or Keys.ShiftKey or Keys.Menu or Keys.ControlKey
                or Keys.LShiftKey or Keys.RShiftKey or Keys.LMenu or Keys.RMenu
                or Keys.LControlKey or Keys.RControlKey or Keys.Tab or Keys.Escape);
    }

    private sealed class ShortcutJsonConverter : JsonConverter<Keys>
    {
        public override Keys Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("快捷键必须是按键名称。");
            string text = reader.GetString()!;
            if (Enum.TryParse(text, ignoreCase: true, out Keys previous) && IsValidKey(previous))
                return previous;
            try
            {
                return ParseKey(text);
            }
            catch (InvalidDataException error)
            {
                throw new JsonException(error.Message, error);
            }
        }

        public override void Write(Utf8JsonWriter writer, Keys value, JsonSerializerOptions options) =>
            writer.WriteStringValue(DescribeKey(value));
    }
}
