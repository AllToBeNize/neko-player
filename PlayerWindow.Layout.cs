using System.Text.Json;

namespace NekoPlayer;

internal sealed partial class PlayerWindow
{
    private readonly Panel video = new() { Dock = DockStyle.Fill, BackColor = Color.Black, TabStop = false };
    private readonly PictureBox framePreview = new()
    {
        Dock = DockStyle.Fill, BackColor = Color.Black, SizeMode = PictureBoxSizeMode.Zoom, Visible = false,
        TabStop = false
    };
    private readonly Panel cover = PlayerTheme.Style(new Panel { Dock = DockStyle.Fill }, ThemeColor.Stage);
    private readonly PlaylistPanel playlist = new();
    private readonly TimelineBar timeline = new()
    {
        Maximum = 10000, SmallChange = 100, Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = "播放进度"
    };
    private readonly TimelineBar frameTimeline = new()
    {
        Dock = DockStyle.Fill, Margin = Padding.Empty, IsFrameStrip = true, AccessibleName = "附近视频帧", Enabled = false
    };
    private readonly TimelineBar volume = new()
    {
        Value = 100, Size = new Size(64, 36), Margin = Padding.Empty, AccessibleName = "音量"
    };
    private readonly Label volumeLevel = PlayerTheme.Style(new SingleLineLabel
    {
        Text = "100%", TextAlign = ContentAlignment.MiddleCenter, Size = new Size(40, 36),
        Margin = new Padding(1, 0, 6, 0), Font = new Font("Consolas", 8.5f), AccessibleName = "当前音量"
    }, foreground: ThemeColor.Muted);
    private readonly Label position = PlayerTheme.Style(new SingleLineLabel
    {
        Text = "00:00 / 00:00", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight,
        Margin = new Padding(8, 0, 5, 0),
        Font = new Font("Consolas", 9)
    }, foreground: ThemeColor.Muted);
    private readonly Label framePosition = PlayerTheme.Style(new SingleLineLabel
    {
        Text = "正在读取帧…", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft,
        Margin = new Padding(6, 0, 5, 0)
    }, foreground: ThemeColor.Muted);
    private readonly TableLayoutPanel frameControls;
    private readonly Label status = PlayerTheme.Style(new Label
    {
        Dock = DockStyle.Bottom, Height = 34, Visible = false, AutoEllipsis = true,
        TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(14, 0, 14, 0)
    }, ThemeColor.Raised, ThemeColor.Text);
    private readonly ToolTip tips = new();
    private readonly List<(PlayerButton Button, PlayerAction Action)> actionButtons = new();
    private readonly TableLayoutPanel layout = new()
    {
        ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
    };
    private readonly TableLayoutPanel transport;
    private readonly TableLayoutPanel viewingArea = new()
    {
        ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Margin = Padding.Empty
    };
    private readonly PlayerButton toggle;
    private readonly PlayerButton mute;
    private readonly PlayerButton gif;
    private readonly PlayerButton playlistButton;
    private readonly PlayerButton previousFile;
    private readonly PlayerButton nextFile;
    private readonly PlayerButton previousFrame;
    private readonly PlayerButton nextFrame;

    internal PlayerWindow(string? initialPath, string? playlistFile = null)
    {
        Text = "Neko Player";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 9f);
        ClientSize = new Size(1120, 660);
        StartPosition = FormStartPosition.CenterScreen;
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

        settings = PlaybackSettings.Load(out string? warning);
        audio = AudioPreferences.Load(out string? audioWarning);
        warning ??= audioWarning;
        PlayerTheme.Select(settings.Theme);
        PlayerTheme.Style(this, ThemeColor.Chrome, ThemeColor.Text);
        queue = new PlaybackQueue(playlistFile ?? Path.Combine(Path.GetDirectoryName(PlaybackSettings.FilePath)!, "playlist.json"));
        try
        {
            queue.Load();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            warning ??= $"读取播放列表失败。{error.Message}";
        }

        var stage = PlayerTheme.Style(new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty }, ThemeColor.Stage);
        stage.Controls.Add(video);
        stage.Controls.Add(framePreview);
        stage.Controls.Add(cover);
        stage.Controls.Add(status);
        BuildCover();
        framePreview.BringToFront();
        cover.BringToFront();
        status.BringToFront();
        AttachDrop(this);
        AttachDrop(stage);
        AttachDrop(cover);
        AttachDrop(framePreview);

        var open = ActionButton(PlayerAction.Open, PlayerGlyph.Open);
        previousFile = ActionButton(PlayerAction.PreviousFile, PlayerGlyph.Previous);
        nextFile = ActionButton(PlayerAction.NextFile, PlayerGlyph.Next);
        toggle = ActionButton(PlayerAction.TogglePlayback, PlayerGlyph.Play, 44, primary: true);
        previousFrame = ActionButton(PlayerAction.PreviousFrame, PlayerGlyph.PreviousFrame);
        nextFrame = ActionButton(PlayerAction.NextFrame, PlayerGlyph.NextFrame);
        mute = ActionButton(PlayerAction.Mute, PlayerGlyph.Volume);
        playlistButton = ActionButton(PlayerAction.Playlist, PlayerGlyph.Queue);
        gif = new PlayerButton("制作 GIF", "", 43, ShowGif) { Text = "GIF", Pill = true };
        var options = new PlayerButton("设置", PlayerGlyph.Settings, 34, ShowSettings);
        tips.SetToolTip(gif, "制作 GIF");
        tips.SetToolTip(options, "设置");

        var left = ButtonGroup(open, previousFile, toggle, nextFile, previousFrame, nextFrame);
        var right = ButtonGroup(mute, volume, volumeLevel, gif, playlistButton, options,
            ActionButton(PlayerAction.FullScreen, PlayerGlyph.Fullscreen));
        right.Anchor = AnchorStyles.Right;
        var buttons = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        buttons.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        buttons.Controls.Add(left, 0, 0);
        buttons.Controls.Add(right, 1, 0);

        var seekBar = TimelineRow(timeline, position);
        frameControls = TimelineRow(frameTimeline, framePosition, compact: true);
        frameControls.Visible = false;
        BindScrubber(timeline);
        BindScrubber(frameTimeline);
        tips.SetToolTip(frameTimeline, "拖动选择附近的帧，较亮的刻度表示已缓存。");
        volume.SeekRequested += (_, _) => SetVolume(volume.Value);
        volume.Dragged += (_, _) => SetVolume(volume.Value);
        UpdateAudioControls();

        transport = PlayerTheme.Style(new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Margin = Padding.Empty,
            Padding = new Padding(12, 5, 12, 6)
        }, ThemeColor.Chrome);
        transport.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        transport.RowStyles.Add(new RowStyle(SizeType.Absolute, 25));
        transport.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        transport.Controls.Add(frameControls, 0, 0);
        transport.Controls.Add(seekBar, 0, 1);
        transport.Controls.Add(buttons, 0, 2);
        viewingArea.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        viewingArea.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
        viewingArea.Controls.Add(stage, 0, 0);
        viewingArea.Controls.Add(transport, 0, 1);
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 274));
        layout.Controls.Add(viewingArea, 0, 0);
        layout.Controls.Add(playlist, 1, 0);
        Controls.Add(layout);
        PlayerTheme.Refresh(this);

        playlist.AddRequested += () => PickFiles(play: false);
        playlist.PlayRequested += PlayQueueItem;
        playlist.RemoveRequested += RemoveQueueItem;
        playlist.ClearRequested += ClearQueue;
        playlist.FilesDropped += files => AddFiles(files, play: false);
        UpdatePlaylist();
        UpdateSidebar();
        UpdateShortcutHints();
        UpdateControls();
        ShowStatus(warning);

        clock.Tick += (_, _) => RefreshPlayer();
        audioSave.Tick += (_, _) => SaveAudio();
        Shown += (_, _) =>
        {
            if (initialPath is not null)
                AddFiles([initialPath], play: true);
        };
    }

    private static TableLayoutPanel TimelineRow(TimelineBar bar, Label label, bool compact = false)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        row.ColumnStyles.Add(compact ? new ColumnStyle(SizeType.Absolute, 222) : new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(compact ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, 158));
        row.Controls.Add(bar, 0, 0);
        row.Controls.Add(label, 1, 0);
        return row;
    }

    private void AttachDrop(Control target)
    {
        target.AllowDrop = true;
        target.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy : DragDropEffects.None;
        target.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
                AddFiles(files, play: true);
        };
    }

    private void BuildCover()
    {
        var stack = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1, RowCount = 3,
            Anchor = AnchorStyles.None
        };
        var tile = new Panel { Size = new Size(58, 58), Anchor = AnchorStyles.None, Margin = new Padding(0, 0, 0, 18) };
        tile.Paint += (_, e) =>
        {
            PlayerTheme.FillRounded(e.Graphics, tile.ClientRectangle, PlayerTheme.Px(tile, 16), PlayerTheme.AccentTint);
            PlayerTheme.Glyph(e.Graphics, PlayerGlyph.Play, tile.ClientRectangle, PlayerTheme.Accent, 18);
        };
        var launch = ActionButton(PlayerAction.Open, "", 116, primary: true);
        launch.Text = "打开视频";
        launch.Anchor = AnchorStyles.None;
        stack.Controls.Add(tile, 0, 0);
        stack.Controls.Add(launch, 0, 1);
        stack.Controls.Add(PlayerTheme.Style(new Label
        {
            Text = "或将文件拖到这里", AutoSize = true, Anchor = AnchorStyles.None,
            Margin = new Padding(0, 10, 0, 0)
        }, foreground: ThemeColor.Muted), 0, 2);
        var center = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 1, Dock = DockStyle.Fill
        };
        center.Controls.Add(stack, 0, 0);
        cover.Controls.Add(center);
        AttachDrop(center);
    }

    private static FlowLayoutPanel ButtonGroup(params Control[] controls)
    {
        var group = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
            Anchor = AnchorStyles.Left, Margin = Padding.Empty
        };
        group.Controls.AddRange(controls);
        return group;
    }

    private PlayerButton ActionButton(PlayerAction action, string glyph, int width = 34, bool primary = false)
    {
        string label = PlaybackSettings.Actions.First(item => item.Action == action).Label;
        var button = new PlayerButton(label, glyph, width, () => RunAction(action)) { Primary = primary };
        actionButtons.Add((button, action));
        return button;
    }

    private void ShowStatus(string? message)
    {
        status.Text = message ?? "";
        status.Visible = !string.IsNullOrEmpty(message);
        if (status.Visible)
            tips.SetToolTip(status, status.Text);
    }

    private void UpdateSidebar()
    {
        bool show = queue.Visible && !fullscreen;
        layout.ColumnStyles[1].Width = show ? PlayerTheme.Px(this, 274) : 0;
        playlist.Visible = show;
        playlistButton.Selected = show;
        MinimumSize = fullscreen ? Size.Empty :
            new Size(PlayerTheme.Px(this, show ? 845 : 577), PlayerTheme.Px(this, 336));
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PlayerTheme.ApplyTitleBar(this);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        UpdateSidebar();
        transport.RowStyles[0].Height = frameRowVisible ? PlayerTheme.Px(this, FrameStripHeight) : 0;
        if (!fullscreen)
            viewingArea.RowStyles[1].Height = TransportHeight;
    }
}
