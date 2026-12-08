namespace NekoPlayer;

internal sealed class PlaylistPanel : UserControl
{
    private readonly ListBox list = PlayerTheme.Style(new ListBox
    {
        BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, IntegralHeight = false,
        Dock = DockStyle.Fill, Margin = Padding.Empty, AccessibleName = "播放列表"
    }, ThemeColor.Sidebar, ThemeColor.Text);
    private readonly Label count = PlayerTheme.Style(new Label
    {
        AutoSize = true, Anchor = AnchorStyles.Left, Margin = Padding.Empty
    }, foreground: ThemeColor.Muted);
    private readonly Label empty = PlayerTheme.Style(new Label
    {
        Text = "拖入文件，或点击 + 添加", TextAlign = ContentAlignment.TopCenter,
        Dock = DockStyle.Fill, Padding = new Padding(8, 34, 8, 0)
    }, foreground: ThemeColor.Muted);
    private readonly ToolTip tips = new();
    private readonly ContextMenuStrip menu = PlayerTheme.Style(new ContextMenuStrip
    {
        ShowImageMargin = false,
        Renderer = new ToolStripProfessionalRenderer(new MenuColors()) { RoundedEdges = false }
    }, ThemeColor.Raised, ThemeColor.Text);
    private readonly ToolStripMenuItem playItem = new("播放所选文件");
    private readonly ToolStripMenuItem removeItem = new("从列表移除");
    private readonly ToolStripMenuItem clearItem = new("清空播放列表");
    private int current = -1;
    private int hovered = -1;

    internal event Action? AddRequested;
    internal event Action<int>? PlayRequested;
    internal event Action<int>? RemoveRequested;
    internal event Action? ClearRequested;
    internal event Action<string[]>? FilesDropped;

    internal PlaylistPanel()
    {
        PlayerTheme.Style(this, ThemeColor.Sidebar);
        Dock = DockStyle.Fill;
        Margin = Padding.Empty;
        Padding = new Padding(1, 0, 0, 0);
        var layout = new TableLayoutPanel
        {
            ColumnCount = 1, RowCount = 2, Dock = DockStyle.Fill,
            Margin = Padding.Empty, Padding = new Padding(12, 4, 12, 10)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 52));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var header = new TableLayoutPanel
        {
            ColumnCount = 4, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty
        };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        header.Controls.Add(new Label
        {
            Text = "播放列表", Font = new Font("Microsoft YaHei UI", 10.5f, FontStyle.Bold),
            Anchor = AnchorStyles.Left, AutoSize = true,
            Margin = new Padding(4, 0, 8, 0)
        }, 0, 0);
        header.Controls.Add(count, 1, 0);
        var add = new PlayerButton("添加文件", PlayerGlyph.Add, 30, () => AddRequested?.Invoke())
        {
            Anchor = AnchorStyles.None, Height = 30
        };
        var more = new PlayerButton("播放列表操作", PlayerGlyph.More, 30, ShowMenu)
        {
            Anchor = AnchorStyles.None, Height = 30
        };
        tips.SetToolTip(add, "添加文件");
        tips.SetToolTip(more, "播放列表操作");
        header.Controls.Add(add, 2, 0);
        header.Controls.Add(more, 3, 0);
        layout.Controls.Add(header, 0, 0);
        var body = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        body.Controls.Add(list);
        body.Controls.Add(empty);
        layout.Controls.Add(body, 0, 1);
        Controls.Add(layout);

        list.DrawItem += DrawRow;
        list.MouseDoubleClick += (_, e) => Play(list.IndexFromPoint(e.Location));
        list.MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right)
                list.SelectedIndex = list.IndexFromPoint(e.Location);
        };
        list.MouseMove += (_, e) =>
        {
            int index = list.IndexFromPoint(e.Location);
            if (index != hovered)
            {
                hovered = index;
                tips.SetToolTip(list, index >= 0 ? (string)list.Items[index] : "");
            }
        };
        list.MouseLeave += (_, _) => hovered = -1;
        list.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                Play(list.SelectedIndex);
            }
            if (e.KeyCode == Keys.Delete)
            {
                e.SuppressKeyPress = true;
                RemoveSelection();
            }
        };
        list.ContextMenuStrip = menu;
        menu.Items.AddRange([playItem, removeItem, new ToolStripSeparator(), clearItem]);
        menu.Opening += (_, _) =>
        {
            playItem.Enabled = removeItem.Enabled = list.SelectedIndex >= 0;
            clearItem.Enabled = list.Items.Count > 0;
        };
        playItem.Click += (_, _) => Play(list.SelectedIndex);
        removeItem.Click += (_, _) => RemoveSelection();
        clearItem.Click += (_, _) => ClearRequested?.Invoke();
        AttachDrop(this);
        AttachDrop(list);
        AttachDrop(empty);
    }

    internal void UpdateFiles(IReadOnlyList<string> files, int active)
    {
        int selection = list.SelectedIndex;
        bool sameFiles = list.Items.Count == files.Count;
        for (int i = 0; sameFiles && i < files.Count; i++)
            sameFiles = (string)list.Items[i] == files[i];
        if (!sameFiles)
        {
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(files.ToArray());
            list.EndUpdate();
            hovered = -1;
            tips.SetToolTip(list, "");
        }
        if (active != current && active >= 0)
            selection = active;
        current = active;
        list.SelectedIndex = Math.Min(selection, list.Items.Count - 1);
        count.Text = files.Count > 0 ? $"{files.Count} 项" : "";
        empty.Visible = files.Count == 0;
        list.Visible = files.Count > 0;
        list.Invalidate();
    }

    private void Play(int index)
    {
        if (index >= 0)
            PlayRequested?.Invoke(index);
    }

    private void RemoveSelection()
    {
        if (list.SelectedIndex >= 0)
            RemoveRequested?.Invoke(list.SelectedIndex);
    }

    private void ShowMenu()
    {
        menu.Show(this, new Point(Math.Max(0, Width - PlayerTheme.Px(this, 158)), PlayerTheme.Px(this, 50)));
    }

    private void DrawRow(object? sender, DrawItemEventArgs e)
    {
        using var background = new SolidBrush(PlayerTheme.Sidebar);
        e.Graphics.FillRectangle(background, e.Bounds);
        if (e.Index < 0 || e.Index >= list.Items.Count)
            return;
        string path = (string)list.Items[e.Index];
        bool playing = e.Index == current;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        Rectangle row = Rectangle.Inflate(e.Bounds, -1, -PlayerTheme.Px(this, 2));
        if (playing || selected)
            PlayerTheme.FillRounded(e.Graphics, row, PlayerTheme.Px(this, 7),
                playing ? PlayerTheme.AccentTint : PlayerTheme.Raised);
        int iconWidth = PlayerTheme.Px(this, 38);
        var icon = new Rectangle(row.Left, row.Top, iconWidth, row.Height);
        PlayerTheme.Glyph(e.Graphics, playing ? PlayerGlyph.Play : PlayerGlyph.Video, icon,
            playing ? PlayerTheme.Accent : PlayerTheme.Muted);
        int left = row.Left + iconWidth;
        int width = Math.Max(1, row.Right - left - PlayerTheme.Px(this, 10));
        int line = PlayerTheme.Px(this, 19);
        int top = row.Top + (row.Height - line * 2) / 2;
        var format = TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        TextRenderer.DrawText(e.Graphics, Path.GetFileName(path), Font, new Rectangle(left, top, width, line),
            playing ? PlayerTheme.Accent : PlayerTheme.Text, format);
        using var small = new Font(Font.FontFamily, 8.25f);
        string folder = Path.GetDirectoryName(path) ?? "";
        string folderName = Path.GetFileName(folder);
        TextRenderer.DrawText(e.Graphics, folderName.Length == 0 ? folder : folderName, small,
            new Rectangle(left, top + line, width, line), PlayerTheme.Muted, format);
        if ((e.State & DrawItemState.Focus) != 0)
            e.DrawFocusRectangle();
    }

    private void AttachDrop(Control target)
    {
        target.AllowDrop = true;
        target.DragEnter += (_, e) => e.Effect = e.Data?.GetDataPresent(DataFormats.FileDrop) == true
            ? DragDropEffects.Copy : DragDropEffects.None;
        target.DragDrop += (_, e) =>
        {
            if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
                FilesDropped?.Invoke(files);
        };
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(PlayerTheme.Edge);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        list.ItemHeight = PlayerTheme.Px(this, 55);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        list.ItemHeight = PlayerTheme.Px(this, 55);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            tips.Dispose();
            menu.Dispose();
        }
        base.Dispose(disposing);
    }

    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => PlayerTheme.Raised;
        public override Color MenuBorder => PlayerTheme.Edge;
        public override Color MenuItemBorder => PlayerTheme.Hover;
        public override Color MenuItemSelected => PlayerTheme.Hover;
        public override Color SeparatorDark => PlayerTheme.Edge;
        public override Color SeparatorLight => PlayerTheme.Edge;
    }
}
