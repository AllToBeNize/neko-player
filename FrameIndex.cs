using System.Diagnostics;
using System.Globalization;

namespace NekoPlayer;

internal sealed class FrameIndex(double[] timestamps, double origin)
{
    internal int Count => timestamps.Length;
    internal double Origin => origin;
    internal double this[int index] => timestamps[index];

    internal int AtOrBefore(double time)
    {
        int index = Array.BinarySearch(timestamps, time);
        return index >= 0 ? index : Math.Max(0, ~index - 1);
    }

    internal int Nearest(double time)
    {
        int before = AtOrBefore(time);
        int after = before + 1;
        return after < Count && Math.Abs(timestamps[after] - time) < Math.Abs(timestamps[before] - time)
            ? after : before;
    }

    internal double SeekTime(int index)
    {
        double time = timestamps[index];
        return Math.Max(0, time - (index == 0 ? 0.00025 : Math.Min(0.00025, (time - timestamps[index - 1]) / 4)));
    }

    internal static async Task<FrameIndex?> Read(string filename, CancellationToken token)
    {
        try
        {
            using var process = FrameTools.Start("ffprobe", [
                "-v", "error", "-select_streams", "V:0", "-threads", "2", "-show_frames", "-show_format",
                "-show_entries", "frame=best_effort_timestamp_time:format=start_time",
                "-of", "compact=p=1:nk=0", "-i", filename
            ]);
            using var stop = token.Register(() => FrameTools.Stop(process));
            Task<string> errors = process.StandardError.ReadToEndAsync();
            var times = new List<double>();
            double start = 0;
            bool valid = true;
            while (await process.StandardOutput.ReadLineAsync(token).ConfigureAwait(false) is string line)
            {
                if (line.StartsWith("frame|", StringComparison.Ordinal))
                {
                    if (!TryNumber(line, "frame|best_effort_timestamp_time=", out double pts) ||
                        (times.Count > 0 && pts <= times[^1]))
                        valid = false;
                    else
                        times.Add(pts);
                }
                if (TryNumber(line, "format|start_time=", out double origin))
                    start = origin;
            }
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            await errors.ConfigureAwait(false);
            if (!valid || process.ExitCode != 0 || times.Count == 0)
                return null;
            for (int i = 0; i < times.Count; i++)
                times[i] -= start;
            return new(times.ToArray(), start);
        }
        catch (Exception error) when (error is IOException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    private static bool TryNumber(string line, string field, out double number)
    {
        number = 0;
        if (!line.StartsWith(field, StringComparison.Ordinal))
            return false;
        ReadOnlySpan<char> value = line.AsSpan(field.Length);
        int delimiter = value.IndexOf('|');
        return double.TryParse(delimiter < 0 ? value : value[..delimiter],
            NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
    }
}

internal static class FrameTools
{
    internal static Process Start(string program, string[] arguments)
    {
        string executable = program + ".exe";
        string besideApp = Path.Combine(AppContext.BaseDirectory, executable);
        var info = new ProcessStartInfo(File.Exists(besideApp) ? besideApp : executable)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (string argument in arguments)
            info.ArgumentList.Add(argument);
        return Process.Start(info) ?? throw new IOException("无法启动视频工具。");
    }

    internal static void Stop(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
