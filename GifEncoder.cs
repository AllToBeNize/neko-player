using System.Diagnostics;
using System.Globalization;

namespace NekoPlayer;

internal sealed record GifRequest(double Start, double End, Rectangle Crop, int Width, int Fps, int Colors);

internal static class GifEncoder
{
    internal static async Task<Bitmap> ReadFrame(string source, double start, string imagePath, CancellationToken token)
    {
        File.Delete(imagePath);
        await Run(["-ss", Seconds(start), "-i", source, "-map", "0:V:0", "-frames:v", "1", imagePath], token);
        if (!File.Exists(imagePath))
            throw new IOException("所选时间没有可用的视频画面。");
        using var image = Image.FromFile(imagePath);
        return new Bitmap(image);
    }

    internal static async Task Encode(string source, GifRequest request, string palette, string gif, CancellationToken token)
    {
        File.Delete(palette);
        File.Delete(gif);
        var crop = request.Crop;
        string filters = FormattableString.Invariant(
            $"crop={crop.Width}:{crop.Height}:{crop.X}:{crop.Y}:exact=1,fps={request.Fps},scale={request.Width}:-1:flags=lanczos,setsar=1");
        string[] input = ["-ss", Seconds(request.Start), "-t", Seconds(request.End - request.Start), "-i", source];
        await Run([..input, "-map", "0:V:0", "-vf", filters + $",palettegen=max_colors={request.Colors}:stats_mode=diff",
            "-frames:v", "1", "-update", "1", palette], token);
        if (!File.Exists(palette))
            throw new IOException("所选时间范围内没有可编码的画面。请延长范围或提高帧率。");
        await Run([..input, "-i", palette, "-filter_complex",
            $"[0:V:0]{filters}[v];[v][1:v]paletteuse=diff_mode=rectangle[gif]", "-map", "[gif]",
            "-loop", "0", gif], token);
        if (!File.Exists(gif) || new FileInfo(gif).Length == 0)
            throw new IOException("所选时间范围内没有生成 GIF。");
    }

    private static string Seconds(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private static async Task Run(string[] arguments, CancellationToken token)
    {
        string besideApp = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        var info = new ProcessStartInfo(File.Exists(besideApp) ? besideApp : "ffmpeg.exe")
        {
            UseShellExecute = false, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (string argument in new[] { "-nostdin", "-hide_banner", "-loglevel", "error", "-y" }.Concat(arguments))
            info.ArgumentList.Add(argument);
        Process process;
        try
        {
            process = Process.Start(info) ?? throw new IOException("无法启动 FFmpeg。");
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            throw new IOException("无法启动 FFmpeg，请将 ffmpeg.exe 放在播放器旁边或加入 PATH。", error);
        }
        using (process)
        {
            Task<string> output = process.StandardError.ReadToEndAsync();
            try
            {
                await process.WaitForExitAsync(token);
            }
            catch (OperationCanceledException)
            {
                try { process.Kill(entireProcessTree: true); }
                catch (InvalidOperationException) { }
                await process.WaitForExitAsync();
                throw;
            }
            if (process.ExitCode != 0)
                throw new IOException($"GIF 处理失败。{(await output).Trim()}");
        }
    }
}
