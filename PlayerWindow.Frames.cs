namespace NekoPlayer;

internal sealed partial class PlayerWindow
{
    private const int FrameStripHeight = 18;
    private PlaybackSeek? seeker;
    private CancellationTokenSource? indexLifetime;
    private Task<FrameIndex?>? indexTask;
    private FrameIndex? frameIndex;
    private FrameWindow? frameWindow;
    private double frameOffset;
    private FrameCache? frameCache;
    private bool indexFailed;
    private bool frameRowVisible;
    private int? settledFrame;
    private int? previewFrame;
    private TimelineBar? scrubBar;
    private int? scrubValue;
    private bool resumeOnRelease;
    private bool resumeAfterSeek;

    private void BindScrubber(TimelineBar bar)
    {
        bar.DragStarted += (_, _) => BeginScrub(bar);
        bar.Dragged += (_, _) => PreviewScrub(bar);
        bar.DragCanceled += (_, _) => EndScrub(bar, update: false);
        bar.SeekRequested += (_, _) => EndScrub(bar, update: true);
    }

    private void BeginScrub(TimelineBar bar)
    {
        if (player is null || !loaded)
            return;
        scrubBar = bar;
        scrubValue = null;
        resumeOnRelease = bar == timeline && ((!player.Flag("pause") && !player.Flag("eof-reached")) || resumeAfterSeek);
        resumeAfterSeek = false;
        autoAdvance = false;
        stepper!.Clear();
        try
        {
            if (!player.Flag("pause"))
                player.Set("pause", "yes");
        }
        catch (InvalidOperationException error)
        {
            scrubBar = null;
            resumeOnRelease = false;
            ShowStatus($"无法预览进度。{error.Message}");
        }
    }

    private void PreviewScrub(TimelineBar bar)
    {
        if (scrubBar != bar || scrubValue == bar.Value)
            return;
        scrubValue = bar.Value;
        SeekFromBar(bar, scrubbing: true);
    }

    private void EndScrub(TimelineBar bar, bool update)
    {
        if (scrubBar != bar)
        {
            if (update)
                SeekFromBar(bar, scrubbing: false);
            return;
        }
        if (update)
            PreviewScrub(bar);
        scrubBar = null;
        scrubValue = null;
        resumeAfterSeek = resumeOnRelease;
        resumeOnRelease = false;
        if (seeker?.Target is null)
            ShowCachedFrame(null);
    }

    private void SeekFromBar(TimelineBar bar, bool scrubbing)
    {
        if (player is null || !loaded)
            return;
        try
        {
            if (bar == frameTimeline)
            {
                if (frameWindow is { } window)
                    SeekFrame(Math.Min(window.First + bar.Value, window.Last));
            }
            else if (player.Number("duration") is double duration)
            {
                double time = duration * bar.Value / bar.Maximum;
                if (scrubbing && frameIndex is { } index)
                    SeekFrame(index.AtOrBefore(time - frameOffset));
                else
                    Seek(time);
            }
        }
        catch (InvalidOperationException error)
        {
            ShowStatus($"跳转失败。{error.Message}");
        }
    }

    private void StepFrame(int direction, bool repeat)
    {
        autoAdvance = resumeAfterSeek = resumeOnRelease = false;
        if (frameIndex is not { } index)
        {
            stepper!.Request(direction, settings.FrameStep, repeat);
            return;
        }
        if (!player!.Flag("pause"))
            player.Set("pause", "yes");
        int current = CurrentFrame(index);
        int next = Math.Clamp(current + direction * settings.FrameStep, 0, index.Count - 1);
        SeekFrame(next);
    }

    private int CurrentFrame(FrameIndex index)
    {
        if (seeker?.Target is SeekPoint point)
            return point.Frame ?? index.AtOrBefore(point.Time - frameOffset);
        double position = (player?.Number("time-pos") ?? 0) - frameOffset;
        if (player?.Flag("pause") == true)
            return settledFrame ?? index.Nearest(position);
        return index.AtOrBefore(position);
    }

    private void SeekFrame(int index)
    {
        if (!player!.Flag("pause"))
            player.Set("pause", "yes");
        autoAdvance = false;
        stepper!.Clear();
        if (frameIndex is not { } track)
            return;
        if ((seeker?.Target?.Frame ?? settledFrame) == index)
            return;
        seeker!.Request(new SeekPoint(FrameTime(track, index), Math.Max(0, track.SeekTime(index) + frameOffset), index));
        ShowCachedFrame(scrubBar is not null ? index : null);
    }

    private void TickSeeking()
    {
        if (seeker is null || player is null)
            return;
        if (seeker.Tick() is SeekPoint done && seeker.Target is null)
        {
            settledFrame = done.Frame;
            if (scrubBar is null)
                ShowCachedFrame(null);
        }
        if (resumeAfterSeek && seeker.Target is null && scrubBar is null)
        {
            resumeAfterSeek = false;
            settledFrame = null;
            autoAdvance = true;
            player.Set("pause", "no");
        }
    }

    private void UpdateFrameTools(bool hasVideo)
    {
        if (frameRowVisible != hasVideo)
        {
            frameRowVisible = hasVideo;
            frameControls.Visible = hasVideo;
            transport.RowStyles[0].Height = hasVideo ? PlayerTheme.Px(this, FrameStripHeight) : 0;
            if (!fullscreen)
                viewingArea.RowStyles[1].Height = TransportHeight;
        }
        if (!hasVideo || player is null)
            return;
        if (indexTask is null && path is not null)
        {
            indexLifetime = new CancellationTokenSource();
            indexTask = FrameIndex.Read(path, indexLifetime.Token);
        }
        if (frameIndex is null && !indexFailed && indexTask?.IsCompleted == true)
        {
            frameIndex = indexTask.IsCompletedSuccessfully ? indexTask.Result : null;
            indexFailed = frameIndex is null;
            if (frameIndex is { } measured)
                frameOffset = measured.Origin - (player.Number("demuxer-start-time") ?? measured.Origin);
            ResetCache();
        }
        if (frameIndex is not { } track)
        {
            frameTimeline.Enabled = false;
            framePosition.Text = indexFailed ? "帧索引不可用" : "正在读取帧…";
            return;
        }
        int current = CurrentFrame(track);
        bool paused = player.Flag("pause");
        if (frameWindow is null || (!frameTimeline.IsScrubbing && !frameWindow.Value.Contains(current)))
            frameWindow = FrameWindow.Around(current, track.Count);
        FrameWindow window = frameWindow.Value;
        frameCache?.Update(window, paused || scrubBar is not null);
        frameTimeline.Maximum = window.Last - window.First;
        frameTimeline.Enabled = window.Last > window.First;
        if (!frameTimeline.IsScrubbing)
            frameTimeline.Value = current - window.First;
        frameTimeline.CachedFrames = frameCache?.CachedFrames ?? 0;
        framePosition.Text = $"帧 {current + 1:N0}";
        if (scrubBar is not null && seeker?.Target?.Frame == current)
            ShowCachedFrame(current);
    }

    private int TransportHeight => PlayerTheme.Px(this, 80 + (frameRowVisible ? FrameStripHeight : 0));

    private double FrameTime(FrameIndex index, int frame) => Math.Max(0, index[frame] + frameOffset);

    private void ResetCache()
    {
        ShowCachedFrame(null);
        frameCache?.Dispose();
        frameCache = null;
        if (!settings.FrameCacheEnabled || frameIndex is not { } track || path is null || player is null)
            return;
        double width = player.Number("video-out-params/dw") ?? player.Number("video-params/w") ?? 480;
        double height = player.Number("video-out-params/dh") ?? player.Number("video-params/h") ?? 270;
        if (width <= 0 || height <= 0)
            return;
        double scale = Math.Min(480 / width, 270 / height);
        var size = new Size(Math.Max(2, (int)(width * scale) / 2 * 2),
            Math.Max(2, (int)(height * scale) / 2 * 2));
        frameCache = new FrameCache(path, track, size);
    }

    private void ShowCachedFrame(int? frame)
    {
        if (previewFrame == frame)
            return;
        Bitmap? image = frame is int number ? frameCache?.ImageAt(number) : null;
        Image? old = framePreview.Image;
        framePreview.Image = image;
        framePreview.Visible = image is not null;
        previewFrame = image is null ? null : frame;
        old?.Dispose();
    }

    private void ClearFrameTools()
    {
        indexLifetime?.Cancel();
        indexLifetime?.Dispose();
        indexLifetime = null;
        indexTask = null;
        frameIndex = null;
        frameWindow = null;
        frameOffset = 0;
        indexFailed = false;
        settledFrame = null;
        scrubBar = null;
        resumeOnRelease = resumeAfterSeek = false;
        seeker?.Clear();
        ResetCache();
        frameTimeline.CachedFrames = 0;
    }
}
