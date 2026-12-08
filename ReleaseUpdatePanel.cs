using Velopack;
using Velopack.Sources;

namespace NekoPlayer;

internal sealed class ReleaseUpdatePanel : FlowLayoutPanel
{
    private const string Repository = "https://github.com/AllToBeNize/neko-player";
    private readonly CancellationTokenSource lifetime = new();
    private readonly Label status;
    private readonly PlayerButton action;
    private UpdateManager? manager;
    private UpdateInfo? available;
    private VelopackAsset? ready;

    internal ReleaseUpdatePanel()
    {
        AutoSize = true;
        Dock = DockStyle.Fill;
        FlowDirection = FlowDirection.TopDown;
        WrapContents = false;
        Margin = new Padding(0, 4, 0, 4);
        status = PlayerTheme.Style(new Label
        {
            AutoSize = true, Margin = new Padding(0, 0, 0, 10),
            Text = $"当前版本 {Application.ProductVersion.Split('+')[0]}"
        }, foreground: ThemeColor.Muted);
        action = new PlayerButton("检查更新", "", 104, async () => await RunUpdateAction())
        {
            Text = "检查更新", Primary = true
        };
        Controls.Add(status);
        Controls.Add(action);
    }

    private async Task RunUpdateAction()
    {
        action.Enabled = false;
        try
        {
            manager ??= new UpdateManager(new GithubSource(Repository, accessToken: null, prerelease: false));
            if (!manager.IsInstalled)
            {
                status.Text = "请从已安装的程序或发布的便携包中检查更新。";
                return;
            }
            if (ready is not null)
            {
                Form? dialog = FindForm();
                Form owner = dialog?.Owner ?? throw new InvalidOperationException("播放器窗口不可用。");
                manager.WaitExitThenApplyUpdates(ready, restart: true);
                owner.BeginInvoke(owner.Close);
                dialog!.Close();
                return;
            }

            CancellationToken cancel = lifetime.Token;
            if (available is null)
            {
                status.Text = "正在检查更新…";
                ready = manager.UpdatePendingRestart;
                if (ready is not null)
                {
                    ShowReady();
                    return;
                }
                available = await manager.CheckForUpdatesAsync().WaitAsync(cancel);
                status.Text = available is { } update
                    ? $"发现新版本 {update.TargetFullRelease.Version}"
                    : "当前已是最新版本。";
                if (available is not null)
                    SetAction("下载更新");
                return;
            }

            status.Text = "正在下载更新…";
            IProgress<int> progress = new Progress<int>(percent =>
            {
                if (!IsDisposed && ready is null)
                    status.Text = $"正在下载更新 {percent}%";
            });
            await manager.DownloadUpdatesAsync(available, progress.Report, cancel);
            ready = manager.UpdatePendingRestart ?? throw new InvalidOperationException("更新包未就绪。");
            ShowReady();
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception)
        {
            if (!IsDisposed)
                status.Text = "更新操作失败，请稍后重试。";
        }
        finally
        {
            if (!IsDisposed)
                action.Enabled = true;
        }
    }

    private void ShowReady()
    {
        status.Text = $"版本 {ready!.Version} 已下载。";
        SetAction("重启更新");
    }

    private void SetAction(string text)
    {
        action.Text = text;
        action.AccessibleName = text;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !IsDisposed)
        {
            lifetime.Cancel();
            lifetime.Dispose();
        }
        base.Dispose(disposing);
    }
}
