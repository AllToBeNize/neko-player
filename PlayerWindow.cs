using System.Globalization;

namespace NekoPlayer;

internal sealed partial class PlayerWindow : Form
{
    private readonly System.Windows.Forms.Timer clock = new() { Interval = 20 };
    private readonly System.Windows.Forms.Timer audioSave = new() { Interval = 250 };
    private readonly PlaybackQueue queue;
    private PlaybackSettings settings;
    private AudioPreferences audio;
    private bool audioDirty;
    private Mpv? player;
    private FrameStepper? stepper;
    private string? path;
    private bool loaded;
    private bool autoAdvance;
    private bool fullscreen;
    private FormWindowState previousWindowState;
    private Rectangle normalBounds;

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        foreach (var (action, _, _) in PlaybackSettings.Actions)
        {
            if (keyData != Keys.None && settings.Shortcuts[action] == keyData)
            {
                PlayerAction command = PlaybackSettings.PrimaryAction(action);
                bool repeat = (msg.LParam.ToInt64() & (1L << 30)) != 0;
                if (!repeat || command is PlayerAction.PreviousFrame or PlayerAction.NextFrame
                    or PlayerAction.Backward or PlayerAction.Forward or PlayerAction.VolumeUp or PlayerAction.VolumeDown)
                    RunAction(command, repeat);
                return true;
            }
        }
        if (fullscreen && keyData == Keys.Escape)
        {
            ToggleFullscreen();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void RunAction(PlayerAction action, bool repeat = false)
    {
        if (action == PlayerAction.Open)
        {
            PickFiles(play: true);
            return;
        }
        if (action == PlayerAction.Playlist)
        {
            queue.Visible = !queue.Visible;
            UpdateSidebar();
            SaveQueue();
            return;
        }
        if (action is PlayerAction.PreviousFile or PlayerAction.NextFile)
        {
            MoveInQueue(action == PlayerAction.PreviousFile ? -1 : 1);
            return;
        }
        if (action == PlayerAction.FullScreen)
        {
            ToggleFullscreen();
            return;
        }
        if (player is null || !loaded)
            return;

        try
        {
            switch (action)
            {
                case PlayerAction.TogglePlayback:
                    stepper!.Clear();
                    if (resumeAfterSeek)
                    {
                        resumeAfterSeek = false;
                    }
                    else if (player.Flag("eof-reached"))
                    {
                        Seek(0);
                        resumeAfterSeek = true;
                    }
                    else if (player.Flag("pause") && seeker?.Target is not null)
                    {
                        resumeAfterSeek = true;
                    }
                    else
                    {
                        autoAdvance = player.Flag("pause");
                        player.Set("pause", autoAdvance ? "no" : "yes");
                        if (autoAdvance)
                            settledFrame = null;
                    }
                    break;
                case PlayerAction.PreviousFrame:
                case PlayerAction.NextFrame:
                    StepFrame(action == PlayerAction.PreviousFrame ? -1 : 1, repeat);
                    break;
                case PlayerAction.Backward:
                case PlayerAction.Forward:
                    double distance = (double)settings.SeekSeconds * (action == PlayerAction.Backward ? -1 : 1);
                    Seek((seeker?.Target?.Time ?? player.Number("time-pos") ?? 0) + distance);
                    break;
                case PlayerAction.VolumeUp:
                case PlayerAction.VolumeDown:
                    SetVolume(volume.Value + (action == PlayerAction.VolumeUp ? 1 : -1) * settings.VolumeStep);
                    break;
                case PlayerAction.Mute:
                    bool muted = !audio.Muted;
                    player.Set("mute", muted ? "yes" : "no");
                    audio = audio with { Muted = muted };
                    UpdateAudioControls();
                    ScheduleAudioSave();
                    break;
            }
        }
        catch (InvalidOperationException error)
        {
            ShowStatus($"播放操作失败。{error.Message}");
        }
    }

    private void OpenFile(string filename)
    {
        try
        {
            string fullPath = Path.GetFullPath(filename);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("无法找到此文件。", fullPath);
            if (player is null)
            {
                player = new Mpv(video.Handle, audio: audio);
                stepper = new FrameStepper(player);
                seeker = new PlaybackSeek(player);
                // mpv creates a child HWND. Keep logical keyboard focus on the player controls.
                video.Enabled = false;
            }
            stepper!.Clear();
            loaded = false;
            ClearFrameTools();
            player.Set("pause", "no");
            player.Command("loadfile", fullPath, "replace");
            path = fullPath;
            autoAdvance = true;
            Text = $"{Path.GetFileName(path)} · Neko Player";
            ShowStatus("正在打开视频…");
            UpdatePlaylist();
            clock.Start();
            UpdateControls();
        }
        catch (Exception error) when (error is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            ShowStatus("缺少兼容的 libmpv-2.dll。请将 Windows x64 版放在播放器旁边。");
        }
        catch (Exception error) when (error is IOException or ArgumentException or InvalidOperationException)
        {
            ShowStatus($"打开失败。{error.Message}");
        }
    }

    private void RefreshPlayer()
    {
        if (player is null)
            return;
        for (var item = player.ReadEvent(); item.Kind != MpvEvent.None; item = player.ReadEvent())
        {
            stepper!.Observe(item.Kind);
            seeker!.Observe(item.Kind);
            if (item.Kind == MpvEvent.FileLoaded)
            {
                loaded = true;
                cover.Visible = false;
                ShowStatus(null);
            }
            if (item.Kind == MpvEvent.EndFile && item.EndError < 0)
            {
                loaded = false;
                autoAdvance = false;
                cover.Visible = true;
                stepper.Clear();
                ClearFrameTools();
                ShowStatus($"无法播放此文件。{Mpv.ErrorText(item.EndError)}");
            }
        }

        try
        {
            stepper!.Tick();
            if (loaded)
                TickSeeking();
            if (loaded && autoAdvance && player.Flag("eof-reached"))
            {
                autoAdvance = false;
                if (queue.IndexOf(path) >= 0)
                    MoveInQueue(1, skipUnavailable: true);
            }
        }
        catch (InvalidOperationException error)
        {
            stepper!.Clear();
            seeker?.Clear();
            resumeAfterSeek = false;
            ShowCachedFrame(null);
            ShowStatus($"逐帧失败。{error.Message}");
        }
        UpdateControls();
    }

    private void UpdateControls()
    {
        double duration = loaded ? player?.Number("duration") ?? 0 : 0;
        bool paused = player?.Flag("pause") == true;
        bool hasVideo = loaded && (frameRowVisible || player?.Number("video-params/w") is not null);
        double? exact = paused && settledFrame is int frame && frameIndex is { } index ? FrameTime(index, frame) : null;
        double current = loaded ? seeker?.Target?.Time ?? exact ?? player?.Number("time-pos") ?? 0 : 0;
        timeline.Enabled = duration > 0;
        toggle.Enabled = volume.Enabled = mute.Enabled = loaded;
        previousFrame.Enabled = nextFrame.Enabled = hasVideo;
        gif.Enabled = hasVideo && duration > 0;
        toggle.Symbol = loaded && !paused ? PlayerGlyph.Pause : PlayerGlyph.Play;
        if (!timeline.IsScrubbing)
            timeline.Value = duration <= 0 ? 0 : (int)Math.Round(Math.Clamp(current / duration, 0, 1) * timeline.Maximum);
        position.Text = $"{FormatTime(current, loaded && paused)} / {FormatTime(duration)}";
        UpdateFrameTools(hasVideo);
    }

    private static string FormatTime(double seconds, bool precision = false)
    {
        var time = TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 31_536_000));
        string stamp = time.TotalHours >= 1 ? $"{(int)time.TotalHours}:{time.Minutes:00}:{time.Seconds:00}"
            : $"{time.Minutes:00}:{time.Seconds:00}";
        return precision ? $"{stamp}.{time.Milliseconds:000}" : stamp;
    }

    private void Seek(double seconds)
    {
        double end = player!.Number("duration") ?? double.MaxValue;
        double target = Math.Clamp(seconds, 0, end);
        stepper!.Clear();
        settledFrame = null;
        ShowCachedFrame(null);
        seeker!.Request(new SeekPoint(target, target));
    }

    private void SetVolume(int requested)
    {
        int next = Math.Clamp(requested, 0, 100);
        if (next == audio.Volume)
            return;
        try
        {
            player?.Set("volume", next.ToString(CultureInfo.InvariantCulture));
            audio = audio with { Volume = next };
            ScheduleAudioSave();
        }
        catch (InvalidOperationException error)
        {
            ShowStatus($"音量调整失败。{error.Message}");
        }
        UpdateAudioControls();
    }

    private void UpdateAudioControls()
    {
        volume.Value = audio.Volume;
        volumeLevel.Text = $"{audio.Volume}%";
        tips.SetToolTip(volume, $"音量 {audio.Volume}%");
        mute.Symbol = audio.Muted ? PlayerGlyph.Mute : PlayerGlyph.Volume;
    }

    private void ScheduleAudioSave()
    {
        audioDirty = true;
        audioSave.Stop();
        audioSave.Start();
    }

    private void SaveAudio()
    {
        audioSave.Stop();
        if (!audioDirty)
            return;
        try
        {
            audio.Save();
            audioDirty = false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"保存音量失败。{error.Message}");
        }
    }

    private void ShowSettings()
    {
        using var dialog = new SettingsWindow(settings);
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            bool cacheChanged = settings.FrameCacheEnabled != dialog.Value.FrameCacheEnabled;
            settings = dialog.Value;
            if (cacheChanged)
                ResetCache();
            UpdateShortcutHints();
        }
    }

    private void UpdateShortcutHints()
    {
        foreach (var (button, action) in actionButtons)
        {
            var (_, label, _) = PlaybackSettings.Actions.First(item => item.Action == action);
            string key = PlaybackSettings.DescribeKey(settings.Shortcuts[action]);
            tips.SetToolTip(button, key.Length > 0 ? $"{label}（{key}）" : label);
        }
    }

    private void ShowGif()
    {
        if (player is null || path is null || player.Number("duration") is not double duration || duration <= 0)
            return;
        try
        {
            stepper!.Clear();
            autoAdvance = resumeAfterSeek = resumeOnRelease = false;
            player.Set("pause", "yes");
            double current = seeker?.Target?.Time ??
                (settledFrame is int frame && frameIndex is { } index ? FrameTime(index, frame) : player.Number("time-pos") ?? 0);
            using var dialog = new GifWindow(path, Math.Max(0.001, duration - frameOffset),
                Math.Max(0, current - frameOffset));
            dialog.ShowDialog(this);
        }
        catch (Exception error) when (error is IOException or InvalidOperationException)
        {
            ShowStatus($"无法打开 GIF 工具。{error.Message}");
        }
    }

    private void PickFiles(bool play)
    {
        using var picker = new OpenFileDialog
        {
            Title = play ? "打开媒体文件" : "添加到播放列表",
            Filter = "媒体文件|*.mp4;*.mkv;*.mov;*.webm;*.avi;*.m4v;*.wmv;*.mpeg;*.ts;*.flv;*.mp3;*.flac;*.wav;*.m4a;*.ogg|所有文件|*.*",
            Multiselect = true
        };
        if (picker.ShowDialog(this) == DialogResult.OK)
            AddFiles(picker.FileNames, play);
    }

    private void AddFiles(IEnumerable<string> paths, bool play)
    {
        string? first = null;
        bool changed = false;
        foreach (string item in paths)
        {
            if (!File.Exists(item))
                continue;
            string fullPath = Path.GetFullPath(item);
            first ??= fullPath;
            changed |= queue.Add(fullPath);
        }
        if (first is null)
        {
            ShowStatus("未找到可打开的本地文件。");
            return;
        }
        if (changed)
            UpdatePlaylist();
        if (play)
            OpenFile(first);
        if (changed)
            SaveQueue();
    }

    private void MoveInQueue(int direction, bool skipUnavailable = false)
    {
        for (int i = queue.IndexOf(path) + direction; i >= 0 && i < queue.Files.Count; i += direction)
        {
            if (!skipUnavailable || File.Exists(queue.Files[i]))
            {
                PlayQueueItem(i);
                return;
            }
        }
    }

    private void PlayQueueItem(int index)
    {
        if (index >= 0 && index < queue.Files.Count)
            OpenFile(queue.Files[index]);
    }

    private void RemoveQueueItem(int index)
    {
        if (index < 0 || index >= queue.Files.Count)
            return;
        queue.RemoveAt(index);
        UpdatePlaylist();
        SaveQueue();
    }

    private void ClearQueue()
    {
        queue.Clear();
        UpdatePlaylist();
        SaveQueue();
    }

    private void UpdatePlaylist()
    {
        int current = queue.IndexOf(path);
        playlist.UpdateFiles(queue.Files, current);
        previousFile.Enabled = current > 0;
        nextFile.Enabled = current + 1 < queue.Files.Count;
    }

    private void SaveQueue()
    {
        try
        {
            queue.Save();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ShowStatus($"保存播放列表失败。{error.Message}");
        }
    }

    private void ToggleFullscreen()
    {
        SuspendLayout();
        if (!fullscreen)
        {
            previousWindowState = WindowState;
            normalBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            var screen = Screen.FromControl(this);
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            fullscreen = true;
            UpdateSidebar();
            Bounds = screen.Bounds;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            Bounds = normalBounds;
            WindowState = previousWindowState;
            fullscreen = false;
            UpdateSidebar();
        }
        transport.Visible = !fullscreen;
        viewingArea.RowStyles[1].Height = fullscreen ? 0 : TransportHeight;
        ResumeLayout(true);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        clock.Stop();
        clock.Dispose();
        SaveAudio();
        audioSave.Dispose();
        ClearFrameTools();
        tips.Dispose();
        player?.Dispose();
        base.OnFormClosed(e);
    }
}
