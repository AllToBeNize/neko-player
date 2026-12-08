namespace NekoPlayer;

internal readonly record struct SeekPoint(double Time, double Destination, int? Frame = null);

internal sealed class PlaybackSeek(Mpv player)
{
    private SeekPoint? pending;
    private SeekPoint? active;
    private long issued;
    private bool started;
    private bool restarted;

    internal SeekPoint? Target => pending ?? active;

    internal void Request(SeekPoint point)
    {
        pending = active == point ? null : point;
    }

    internal void Observe(MpvEvent kind)
    {
        if (active is null)
            return;
        if (kind == MpvEvent.Seek)
            started = true;
        if (kind == MpvEvent.PlaybackRestart && started)
            restarted = true;
    }

    internal SeekPoint? Tick()
    {
        SeekPoint? completed = null;
        bool seeking = player.Flag("seeking");
        long now = Environment.TickCount64;
        if (active.HasValue && (restarted || (!seeking && now - issued >= 300)))
        {
            completed = active;
            active = null;
        }
        if (active is null && !seeking && pending is SeekPoint next)
        {
            player.Seek(next.Destination);
            pending = null;
            active = next;
            issued = now;
            started = restarted = false;
        }
        return completed;
    }

    internal void Clear() => active = pending = null;
}
