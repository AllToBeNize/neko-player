using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace NekoPlayer;

internal readonly record struct FrameWindow(int First, int Last)
{
    internal const int Radius = 10;
    internal bool Contains(int frame) => frame >= First && frame <= Last;
    internal static FrameWindow Around(int frame, int count) =>
        new(Math.Max(0, frame - Radius), frame + Math.Min(Radius, count - frame - 1));
}

internal sealed class FrameCache(string filename, FrameIndex index, Size previewSize) : IDisposable
{
    private static readonly Regex FrameTimestamp = new(@"\bn:\s*(\d+)\s+pts:\s*(-?\d+)\b");
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<int, byte[]> frames = new();
    private Task<Dictionary<int, byte[]>>? worker;
    private FrameWindow? window;
    private bool attempted;

    internal void Update(FrameWindow next, bool prefetch)
    {
        if (window != next)
        {
            window = next;
            attempted = false;
            foreach (int number in frames.Keys.Where(number => !next.Contains(number)).ToArray())
                frames.Remove(number);
        }
        if (worker?.IsCompleted == true)
        {
            if (worker.IsCompletedSuccessfully)
            {
                foreach (var (number, pixels) in worker.Result)
                    if (next.Contains(number))
                        frames[number] = pixels;
            }
            worker = null;
        }
        if (!prefetch || attempted || worker is not null)
            return;
        attempted = true;
        int first = next.First;
        int last = next.Last;
        while (first <= last && frames.ContainsKey(first))
            first++;
        while (first <= last && frames.ContainsKey(last))
            last--;
        if (first <= last)
            worker = ReadBatch(first, last - first + 1, lifetime.Token);
    }

    internal Bitmap? ImageAt(int frame)
    {
        if (!frames.TryGetValue(frame, out byte[]? pixels))
            return null;
        var bitmap = new Bitmap(previewSize.Width, previewSize.Height, PixelFormat.Format32bppRgb);
        BitmapData data = bitmap.LockBits(new Rectangle(Point.Empty, previewSize),
            ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return bitmap;
    }

    internal uint CachedFrames
    {
        get
        {
            if (window is not { } visible)
                return 0;
            uint mask = 0;
            foreach (int number in frames.Keys)
                mask |= 1u << (number - visible.First);
            return mask;
        }
    }

    private async Task<Dictionary<int, byte[]>> ReadBatch(int start, int count, CancellationToken token)
    {
        var result = new Dictionary<int, byte[]>();
        try
        {
            string time = index.SeekTime(start).ToString("0.######", CultureInfo.InvariantCulture);
            string filters = FormattableString.Invariant(
                $"scale={previewSize.Width}:{previewSize.Height}:flags=fast_bilinear,setsar=1,settb=AVTB,showinfo=checksum=0");
            using var process = FrameTools.Start("ffmpeg", [
                "-nostdin", "-hide_banner", "-loglevel", "info", "-copyts", "-ss", time, "-threads", "2",
                "-i", filename, "-map", "0:V:0", "-an", "-sn", "-filter_threads", "1", "-vf", filters,
                "-frames:v", count.ToString(CultureInfo.InvariantCulture), "-fps_mode", "passthrough",
                "-pix_fmt", "bgra", "-f", "rawvideo", "pipe:1"
            ]);
            using var stop = token.Register(() => FrameTools.Stop(process));
            Task<string> log = process.StandardError.ReadToEndAsync(token);
            var framesRead = new List<byte[]>(count);
            var stream = process.StandardOutput.BaseStream;
            for (int i = 0; i < count; i++)
            {
                var pixels = new byte[previewSize.Width * previewSize.Height * 4];
                if (await stream.ReadAtLeastAsync(pixels, pixels.Length, false, token).ConfigureAwait(false)
                    != pixels.Length)
                    break;
                framesRead.Add(pixels);
            }
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            foreach (Match match in FrameTimestamp.Matches(await log.ConfigureAwait(false)))
            {
                if (!int.TryParse(match.Groups[1].Value, out int number) || number >= framesRead.Count ||
                    !long.TryParse(match.Groups[2].Value, out long pts))
                    continue;
                double timeAt = pts / 1_000_000d - index.Origin;
                int actual = index.Nearest(timeAt);
                if (Math.Abs(index[actual] - timeAt) <= 0.000002)
                    result.TryAdd(actual, framesRead[number]);
            }
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception) { }
        return result;
    }

    public void Dispose()
    {
        lifetime.Cancel();
        lifetime.Dispose();
        frames.Clear();
    }
}
