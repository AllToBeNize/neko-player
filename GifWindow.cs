namespace NekoPlayer;

internal sealed class GifWindow : Form
{
    private readonly string source;
    private readonly string work = Path.Combine(Path.GetTempPath(), "neko-gif-" + Guid.NewGuid().ToString("N"));
    private readonly CancellationTokenSource lifetime = new();
    private readonly CropPreview crop = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
    private readonly PictureBox preview = PlayerTheme.Style(new PictureBox
    {
        Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom
    }, ThemeColor.Stage);
    private readonly NumericUpDown start = Number(0, 1, 3);
    private readonly NumericUpDown end = Number(0, 1, 3);
    private readonly NumericUpDown width = Number(2, 8192);
    private readonly NumericUpDown fps = Number(1, 50);
    private readonly NumericUpDown colors = Number(4, 256);
    private readonly Label status = PlayerTheme.Style(new Label
    {
        AutoSize = true, Text = "正在读取视频画面…", Anchor = AnchorStyles.Left
    }, foreground: ThemeColor.Muted);
    private readonly PlayerButton generate;
    private readonly PlayerButton save;
    private readonly TableLayoutPanel controls;
    private bool busy;
    private bool closing;
    private string GifPath => Path.Combine(work, "preview.gif");

    internal GifWindow(string source, double duration, double current)
    {
        this.source = source;
        Text = "制作 GIF · Neko Player";
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Microsoft YaHei UI", 9);
        PlayerTheme.Style(this, ThemeColor.Chrome, ThemeColor.Text);
        StartPosition = FormStartPosition.CenterParent;
        ShowIcon = false;
        ClientSize = new Size(1040, 530);
        MinimumSize = new Size(780, 390);

        decimal last = Math.Max(0.001m, (decimal)Math.Min(duration, 100_000_000));
        start.Maximum = end.Maximum = last;
        start.Value = Math.Clamp((decimal)current, 0, Math.Max(0, last - 0.1m));
        end.Value = Math.Min(last, start.Value + 3);
        width.Value = 480;
        fps.Value = 15;
        colors.Value = 192;

        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill, Padding = new Padding(14, 10, 14, 12)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var pictures = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill };
        pictures.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        pictures.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        pictures.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        pictures.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        pictures.Controls.Add(PanelTitle("原画面 · 拖框选择区域"), 0, 0);
        pictures.Controls.Add(PanelTitle("GIF 预览"), 1, 0);
        pictures.Controls.Add(crop, 0, 1);
        pictures.Controls.Add(preview, 1, 1);
        layout.Controls.Add(pictures, 0, 0);

        controls = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill, AutoSize = true, Margin = new Padding(0, 8, 0, 0)
        };
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        controls.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var parameters = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Dock = DockStyle.Fill };
        AddField(parameters, "起点（秒）", start);
        AddField(parameters, "终点（秒）", end);
        AddField(parameters, "宽度（像素）", width);
        AddField(parameters, "帧率", fps);
        AddField(parameters, "颜色数", colors);
        controls.Controls.Add(parameters, 0, 0);
        controls.SetColumnSpan(parameters, 2);
        var reload = new PlayerButton("显示起点画面", "", 98, async () => await LoadFrame()) { Text = "显示起点画面" };
        var reset = new PlayerButton("整幅画面", "", 74, crop.ClearSelection) { Text = "整幅画面" };
        generate = new PlayerButton("生成预览", "", 80, async () => await Generate()) { Text = "生成预览", Primary = true };
        save = new PlayerButton("保存 GIF", "", 76, Save) { Text = "保存 GIF", Enabled = false };
        var commands = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0, 6, 0, 0)
        };
        commands.Controls.AddRange([reset, reload, generate, save]);
        controls.Controls.Add(status, 0, 1);
        controls.Controls.Add(commands, 1, 1);
        layout.Controls.Add(controls, 0, 1);
        Controls.Add(layout);

        foreach (NumericUpDown input in new[] { start, end, width, fps, colors })
            input.ValueChanged += (_, _) => InvalidatePreview();
        crop.SelectionChanged += (_, _) => InvalidatePreview();
        generate.Enabled = false;
        Shown += async (_, _) => await LoadFrame();
    }

    private static NumericUpDown Number(int min, int max, int decimals = 0) => PlayerTheme.Style(new NumericUpDown
    {
        Minimum = min, Maximum = max, DecimalPlaces = decimals,
        Width = decimals == 0 ? 70 : 92, Increment = decimals == 0 ? 1 : 0.1m
    }, ThemeColor.Raised, ThemeColor.Text);

    private static Label PanelTitle(string title) => PlayerTheme.Style(new Label
    {
        AutoSize = true, Text = title, Margin = new Padding(0, 0, 0, 7)
    }, foreground: ThemeColor.Muted);

    private static void AddField(FlowLayoutPanel row, string label, NumericUpDown input)
    {
        input.AccessibleName = label;
        row.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(4, 7, 2, 0) });
        row.Controls.Add(input);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        PlayerTheme.ApplyTitleBar(this);
    }

    private async Task LoadFrame()
    {
        await Run("正在读取起点画面…", async () =>
        {
            var image = await GifEncoder.ReadFrame(source, (double)start.Value,
                Path.Combine(work, "frame.png"), lifetime.Token);
            crop.SetFrame(image);
            status.Text = $"选区 {crop.SelectedArea.Width} × {crop.SelectedArea.Height}";
        });
    }

    private async Task Generate()
    {
        if (end.Value <= start.Value)
        {
            status.Text = "终点必须晚于起点。";
            return;
        }
        if (crop.FrameSize is null)
            return;
        var request = new GifRequest((double)start.Value, (double)end.Value, crop.SelectedArea,
            Math.Min((int)width.Value, crop.SelectedArea.Width), (int)fps.Value, (int)colors.Value);
        await Run("正在编码 GIF…", async () =>
        {
            await GifEncoder.Encode(source, request, Path.Combine(work, "palette.png"), GifPath, lifetime.Token);
            preview.Image = Image.FromFile(GifPath);
            status.Text = $"{preview.Image.Width} × {preview.Image.Height} · " +
                $"{new FileInfo(GifPath).Length / 1024.0:N1} KiB";
        });
    }

    private async Task Run(string label, Func<Task> operation)
    {
        if (busy)
            return;
        InvalidatePreview();
        busy = true;
        controls.Enabled = crop.Enabled = false;
        status.Text = label;
        try
        {
            Directory.CreateDirectory(work);
            await operation();
        }
        catch (OperationCanceledException) when (closing) { }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            status.Text = "操作失败。";
            MessageBox.Show(this, error.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            busy = false;
            controls.Enabled = crop.Enabled = true;
            generate.Enabled = crop.FrameSize.HasValue;
            save.Enabled = preview.Image is not null;
            if (closing)
                Close();
        }
    }

    private void InvalidatePreview()
    {
        Image? previous = preview.Image;
        preview.Image = null;
        previous?.Dispose();
        save.Enabled = false;
        if (crop.FrameSize.HasValue)
            status.Text = $"选区 {crop.SelectedArea.Width} × {crop.SelectedArea.Height}";
    }

    private void Save()
    {
        using var picker = new SaveFileDialog
        {
            Filter = "GIF 动图|*.gif", AddExtension = true,
            FileName = Path.GetFileNameWithoutExtension(source) + ".gif"
        };
        if (picker.ShowDialog(this) != DialogResult.OK)
            return;
        string temporary = Path.Combine(Path.GetDirectoryName(picker.FileName)!, $".neko-{Guid.NewGuid():N}.tmp");
        try
        {
            File.Copy(GifPath, temporary);
            File.Move(temporary, picker.FileName, overwrite: true);
            status.Text = $"已保存 {Path.GetFileName(picker.FileName)}";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, error.Message, "无法保存 GIF", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            try { File.Delete(temporary); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy)
        {
            e.Cancel = true;
            closing = true;
            lifetime.Cancel();
        }
        base.OnFormClosing(e);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        InvalidatePreview();
        lifetime.Dispose();
        try
        {
            foreach (string name in new[] { "frame.png", "palette.png", "preview.gif" })
                File.Delete(Path.Combine(work, name));
            Directory.Delete(work);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        base.OnFormClosed(e);
    }
}
