using System.Text.Json;

namespace NekoPlayer;

internal sealed class SettingsWindow : Form
{
    private enum Page { Appearance, Shortcuts, Playback, Update }

    private sealed record SettingRow(Page Page, Control Control, string Terms, TextBox? Shortcut = null);

    private readonly Dictionary<PlayerAction, TextBox> keys = new();
    private readonly Dictionary<ThemeId, ThemeOption> themes = new();
    private readonly Dictionary<Page, PlayerButton> tabs = new();
    private readonly Dictionary<Page, Label> headings = new();
    private readonly List<SettingRow> rows = new();
    private readonly ThemeId originalTheme;
    private readonly TextBox search = PlayerTheme.Style(new TextBox
    {
        PlaceholderText = "搜索设置", AccessibleName = "搜索设置", BorderStyle = BorderStyle.FixedSingle,
        Width = 185, Anchor = AnchorStyles.Right, Margin = new Padding(0, 0, 2, 0)
    }, ThemeColor.Raised, ThemeColor.Text);
    private readonly Label noResults = PlayerTheme.Style(new Label
    {
        Text = "未找到匹配的设置", AutoSize = true, Margin = new Padding(7, 12, 0, 0)
    }, foreground: ThemeColor.Muted);
    private readonly Label shortcutHint = PlayerTheme.Style(new Label
    {
        Text = "输入按键名称，例如 Ctrl+O。留空可取消绑定。",
        AutoSize = true, Anchor = AnchorStyles.Left
    }, foreground: ThemeColor.Muted);
    private readonly TableLayoutPanel content = new()
    {
        ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Dock = DockStyle.Top, Margin = Padding.Empty, Padding = new Padding(0, 4, 12, 8)
    };
    private readonly Panel scroll = new() { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
    private readonly StepInput seconds = new("时间跳转", 0.01m, 3600, 0.1m, 2);
    private readonly StepInput volume = new("音量步进", 1, 100, 1);
    private readonly StepInput frames = new("单次逐帧", 1, 120, 1);
    private readonly PlayerButton cache;
    private bool cacheEnabled;
    private Page page;

    internal PlaybackSettings Value { get; private set; }

    internal SettingsWindow(PlaybackSettings settings)
    {
        Value = settings;
        originalTheme = settings.Theme;
        Text = "设置 · Neko Player";
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        ShowIcon = false;
        ClientSize = new Size(660, 496);
        MinimumSize = new Size(570, 410);
        Font = new Font("Microsoft YaHei UI", 9);
        PlayerTheme.Style(this, ThemeColor.Chrome, ThemeColor.Text);

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 51));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        layout.Controls.Add(Header(), 0, 0);
        scroll.Controls.Add(content);
        layout.Controls.Add(scroll, 0, 1);
        cache = new PlayerButton("预览帧缓存", "", 88, () => SetCacheEnabled(!cacheEnabled))
        {
            Anchor = AnchorStyles.Right, Pill = true
        };
        BuildRows();

        var footer = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0)
        };
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.Controls.Add(shortcutHint, 0, 0);
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = Padding.Empty
        };
        var reset = new PlayerButton("恢复默认", "", 74, () => Fill(new PlaybackSettings())) { Text = "恢复默认" };
        var save = new PlayerButton("保存", "", 62, Save) { Text = "保存", Primary = true };
        var cancel = new PlayerButton("取消", "", 58, () => DialogResult = DialogResult.Cancel)
        {
            Text = "取消", DialogResult = DialogResult.Cancel
        };
        buttons.Controls.AddRange([reset, cancel, save]);
        footer.Controls.Add(buttons, 1, 0);
        layout.Controls.Add(footer, 0, 2);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
        search.TextChanged += (_, _) => FilterRows();
        Fill(settings);
        FilterRows();
    }

    private Control Header()
    {
        var header = new TableLayoutPanel
        {
            ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var buttons = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = Padding.Empty
        };
        AddTab(Page.Appearance, "外观", 70);
        AddTab(Page.Shortcuts, "快捷键", 78);
        AddTab(Page.Playback, "步进与缓存", 100);
        AddTab(Page.Update, "更新", 65);
        header.Controls.Add(buttons, 0, 0);
        var searchIcon = new Panel
        {
            Size = new Size(26, 30), Anchor = AnchorStyles.None, Margin = Padding.Empty
        };
        searchIcon.Paint += (_, e) => PlayerTheme.Glyph(e.Graphics, PlayerGlyph.Search, searchIcon.ClientRectangle, PlayerTheme.Muted, 9);
        searchIcon.Click += (_, _) => search.Focus();
        header.Controls.Add(searchIcon, 1, 0);
        header.Controls.Add(search, 2, 0);
        return header;

        void AddTab(Page item, string label, int width)
        {
            var tab = new PlayerButton(label, "", width, () => SelectPage(item)) { Text = label };
            tabs.Add(item, tab);
            buttons.Controls.Add(tab);
        }
    }

    private void BuildRows()
    {
        AddHeading(Page.Appearance, "外观");
        var choices = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 10)
        };
        foreach (ThemePalette palette in PlayerTheme.Palettes)
        {
            var option = new ThemeOption(palette) { Margin = new Padding(3, 0, 7, 7) };
            option.CheckedChanged += (_, _) =>
            {
                if (option.Checked && Visible)
                    PlayerTheme.Select(palette.Id);
            };
            themes.Add(palette.Id, option);
            choices.Controls.Add(option);
        }
        AddSetting(Page.Appearance, "外观主题", choices, "颜色 配色 界面 夜紫 石墨 海蓝 云白 深色 浅色 theme color",
            fullWidth: true);

        AddHeading(Page.Shortcuts, "快捷键");
        foreach (var (action, label, defaultKey) in PlaybackSettings.Actions)
        {
            var input = PlayerTheme.Style(new TextBox
            {
                AccessibleName = label, Width = 156, Anchor = AnchorStyles.Right, BorderStyle = BorderStyle.FixedSingle
            }, ThemeColor.Raised, ThemeColor.Text);
            keys.Add(action, input);
            AddSetting(Page.Shortcuts, label, input, ShortcutTerms(action) + " " + PlaybackSettings.DescribeKey(defaultKey),
                shortcut: input);
        }

        AddHeading(Page.Playback, "步进与缓存");
        AddSetting(Page.Playback, "时间跳转", seconds, "步进 秒 进度 快进 快退 E R seek",
            "每次快捷键跳转的秒数");
        AddSetting(Page.Playback, "单次逐帧", frames, "步进 前帧 后帧 D F frame",
            "每次快捷键移动的帧数");
        AddSetting(Page.Playback, "音量步进", volume, "声音 大小 W S 音量 百分比 volume",
            "每次调节的百分点");
        AddSetting(Page.Playback, "预览帧缓存", cache, "缓存 预览 帧进度 拖动 内存 frame cache ffmpeg",
            "以当前位置为中心，前后各缓存十帧");
        AddHeading(Page.Update, "更新");
        AddSetting(Page.Update, "程序版本", new ReleaseUpdatePanel(),
            "GitHub Release 检查下载 安装 重启升级 版本号 update version release", fullWidth: true);
        AddContent(noResults);
    }

    private static string ShortcutTerms(PlayerAction action) => PlaybackSettings.PrimaryAction(action) switch
    {
        PlayerAction.PreviousFrame => "上一帧 帧进度 步进 frame",
        PlayerAction.NextFrame => "下一帧 帧进度 步进 frame",
        PlayerAction.Backward => "快退 时间跳转 进度 seek",
        PlayerAction.Forward => "快进 时间跳转 进度 seek",
        PlayerAction.VolumeUp or PlayerAction.VolumeDown or PlayerAction.Mute => "声音 volume mute",
        PlayerAction.Playlist or PlayerAction.PreviousFile or PlayerAction.NextFile => "队列 列表 playlist",
        PlayerAction.FullScreen => "屏幕 fullscreen",
        _ => ""
    };

    private void AddHeading(Page item, string title)
    {
        var label = new Label
        {
            Text = title, AutoSize = true, Font = new Font("Microsoft YaHei UI", 10, FontStyle.Bold),
            Margin = new Padding(7, 9, 0, 5)
        };
        headings.Add(item, label);
        AddContent(label);
    }

    private void AddSetting(Page item, string title, Control input, string terms, string? hint = null,
        bool fullWidth = false, TextBox? shortcut = null)
    {
        var row = PlayerTheme.Style(new TableLayoutPanel
        {
            ColumnCount = fullWidth ? 1 : 2, RowCount = fullWidth ? 2 : 1,
            AutoSize = true, Dock = DockStyle.Fill, Padding = new Padding(8, 5, 8, 5),
            Margin = new Padding(0, 2, 0, 2)
        }, ThemeColor.Sidebar);
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        if (!fullWidth)
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var labels = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.TopDown,
            Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 12, 0)
        };
        labels.Controls.Add(new Label { Text = title, AutoSize = true, Margin = new Padding(0, 2, 0, 2) });
        if (hint is not null)
            labels.Controls.Add(PlayerTheme.Style(new Label
            {
                Text = hint, AutoSize = true, Margin = new Padding(0, 1, 0, 0)
            }, foreground: ThemeColor.Muted));
        row.Controls.Add(labels, 0, 0);
        row.Controls.Add(input, fullWidth ? 0 : 1, fullWidth ? 1 : 0);
        rows.Add(new SettingRow(item, row, $"{tabs[item].Text} {title} {terms} {hint}", shortcut));
        AddContent(row);
    }

    private void AddContent(Control control) => content.Controls.Add(control, 0, content.RowCount++);

    private void SelectPage(Page item)
    {
        page = item;
        if (search.TextLength > 0)
            search.Clear();
        else
            FilterRows();
    }

    private void FilterRows()
    {
        string[] words = search.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var matched = new HashSet<Page>();
        content.SuspendLayout();
        foreach (SettingRow row in rows)
        {
            string searchable = row.Terms + " " + row.Shortcut?.Text;
            bool visible = words.Length == 0 ? row.Page == page :
                words.All(word => searchable.Contains(word, StringComparison.OrdinalIgnoreCase));
            row.Control.Visible = visible;
            if (visible)
                matched.Add(row.Page);
        }
        foreach (var (item, label) in headings)
            label.Visible = words.Length > 0 && matched.Contains(item);
        foreach (var (item, tab) in tabs)
            tab.Selected = words.Length == 0 && item == page;
        noResults.Visible = matched.Count == 0;
        shortcutHint.Visible = matched.Contains(Page.Shortcuts);
        content.ResumeLayout(true);
        scroll.AutoScrollPosition = Point.Empty;
    }

    protected override bool ProcessCmdKey(ref Message message, Keys data)
    {
        if (data == Keys.Escape && search.TextLength > 0 && search.Focused)
        {
            search.Clear();
            return true;
        }
        if (data == (Keys.Control | Keys.F))
        {
            search.Focus();
            search.SelectAll();
            return true;
        }
        return base.ProcessCmdKey(ref message, data);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PlayerTheme.ApplyTitleBar(this);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        base.OnFormClosed(e);
        if (DialogResult != DialogResult.OK)
            PlayerTheme.Select(originalTheme);
    }

    private void Fill(PlaybackSettings settings)
    {
        themes[settings.Theme].Checked = true;
        seconds.Value = settings.SeekSeconds;
        volume.Value = settings.VolumeStep;
        frames.Value = settings.FrameStep;
        SetCacheEnabled(settings.FrameCacheEnabled);
        foreach (var (action, input) in keys)
            input.Text = PlaybackSettings.DescribeKey(settings.Shortcuts[action]);
    }

    private void SetCacheEnabled(bool enabled)
    {
        cacheEnabled = enabled;
        cache.Selected = enabled;
        cache.Text = enabled ? "已开启" : "已关闭";
        cache.AccessibleName = "预览帧缓存，" + cache.Text;
    }

    private void Save()
    {
        try
        {
            var settings = new PlaybackSettings
            {
                SeekSeconds = seconds.Value,
                VolumeStep = (int)volume.Value,
                FrameStep = (int)frames.Value,
                FrameCacheEnabled = cacheEnabled,
                Theme = themes.First(pair => pair.Value.Checked).Key,
                Shortcuts = keys.ToDictionary(pair => pair.Key, pair => PlaybackSettings.ParseKey(pair.Value.Text))
            };
            settings.Save();
            Value = settings;
            PlayerTheme.Select(settings.Theme);
            DialogResult = DialogResult.OK;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(this, error.Message, "无法保存设置", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
