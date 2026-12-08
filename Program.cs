using Velopack;

namespace NekoPlayer;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
        ApplicationConfiguration.Initialize();
        Application.Run(new PlayerWindow(args.FirstOrDefault(File.Exists)));
    }
}
