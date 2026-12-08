namespace NekoPlayer;

internal sealed class FrameStepper(Mpv player)
{
    private readonly LinkedList<(int Direction, int Count)> queued = new();
    private Step? active;
    private bool seekStarted;
    private bool seekFinished;

    private sealed record Step(int Direction, double Position, long Started);

    internal void Request(int direction, int count, bool repeat = false)
    {
        // Keep intentional presses in order. A held key should stop stepping when released,
        // even when the decoder is too slow to keep up with the keyboard repeat rate.
        if (repeat && (active is not null || queued.Count > 0))
            return;
        if (queued.Count < 16)
            queued.AddLast((direction, count));
    }

    internal void Observe(MpvEvent kind)
    {
        if (active?.Direction != -1)
            return;
        if (kind == MpvEvent.Seek)
            seekStarted = true;
        if (kind == MpvEvent.PlaybackRestart && seekStarted)
            seekFinished = true;
    }

    internal void Tick()
    {
        if (active is Step step)
        {
            if (Environment.TickCount64 - step.Started > 5000)
            {
                Clear();
                return;
            }
            bool complete = step.Direction < 0
                ? seekFinished || (!player.Flag("seeking") && player.Number("time-pos") == 0)
                : player.Flag("pause") &&
                    (player.Number("time-pos") != step.Position || player.Flag("eof-reached"));
            if (!complete)
                return;
            active = null;
        }
        if (queued.Count == 0 || player.Flag("seeking"))
            return;

        var (direction, count) = queued.First!.Value;
        if (direction == 1 || count == 1)
            queued.RemoveFirst();
        else
            queued.First.Value = (direction, count - 1);

        if (player.Number("time-pos") is not double pos || player.Number("video-params/w") is null)
            return;
        if ((direction < 0 && pos <= 0) || (direction > 0 && player.Flag("eof-reached")))
        {
            player.Set("pause", "yes");
            return;
        }

        seekStarted = seekFinished = false;
        active = new Step(direction, pos, Environment.TickCount64);
        if (direction < 0)
        {
            player.Set("pause", "yes");
            player.Command("frame-back-step");
        }
        else
        {
            player.Command("frame-step", count.ToString(System.Globalization.CultureInfo.InvariantCulture), "mute");
        }
    }

    internal void Clear()
    {
        active = null;
        queued.Clear();
        seekStarted = seekFinished = false;
    }
}
