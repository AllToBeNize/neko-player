namespace NekoPlayer;

internal sealed class CropPreview : Control
{
    private Bitmap? frame;
    private Point start;
    private Rectangle? selection;

    internal event EventHandler? SelectionChanged;
    internal Size? FrameSize => frame?.Size;
    internal Rectangle SelectedArea => selection ?? new Rectangle(Point.Empty, frame?.Size ?? Size.Empty);

    internal CropPreview()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        PlayerTheme.Style(this, ThemeColor.Stage);
        Cursor = Cursors.Cross;
        AccessibleName = "在视频画面上拖动选择 GIF 区域";
    }

    internal void SetFrame(Bitmap image)
    {
        if (frame?.Size != image.Size)
            selection = null;
        frame?.Dispose();
        frame = image;
        Invalidate();
    }

    internal void ClearSelection()
    {
        selection = null;
        Invalidate();
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private Rectangle ImageBounds
    {
        get
        {
            if (frame is null || ClientSize.Width <= 0 || ClientSize.Height <= 0)
                return Rectangle.Empty;
            double scale = Math.Min(Width / (double)frame.Width, Height / (double)frame.Height);
            int width = Math.Max(1, (int)(frame.Width * scale));
            int height = Math.Max(1, (int)(frame.Height * scale));
            return new Rectangle((Width - width) / 2, (Height - height) / 2, width, height);
        }
    }

    private Point ToSource(Point point)
    {
        Rectangle image = ImageBounds;
        return new Point(
            (int)Math.Round(Math.Clamp((point.X - image.X) / (double)image.Width, 0, 1) * frame!.Width),
            (int)Math.Round(Math.Clamp((point.Y - image.Y) / (double)image.Height, 0, 1) * frame.Height));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left || !ImageBounds.Contains(e.Location))
            return;
        start = ToSource(e.Location);
        Capture = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Capture)
            SelectTo(e.Location);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!Capture || e.Button != MouseButtons.Left)
            return;
        SelectTo(e.Location);
        Capture = false;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void SelectTo(Point location)
    {
        Point end = ToSource(location);
        var next = Rectangle.FromLTRB(Math.Min(start.X, end.X), Math.Min(start.Y, end.Y),
            Math.Max(start.X, end.X), Math.Max(start.Y, end.Y));
        if (next.Width >= 2 && next.Height >= 2)
            selection = next;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (frame is null)
            return;
        Rectangle image = ImageBounds;
        e.Graphics.DrawImage(frame, image);
        if (selection is not Rectangle area)
            return;
        RectangleF selected = new(
            image.X + area.X * image.Width / (float)frame.Width,
            image.Y + area.Y * image.Height / (float)frame.Height,
            area.Width * image.Width / (float)frame.Width,
            area.Height * image.Height / (float)frame.Height);
        using var outside = new Region(image);
        outside.Exclude(selected);
        using var shade = new SolidBrush(Color.FromArgb(142, Color.Black));
        using var outline = new Pen(PlayerTheme.Accent, PlayerTheme.Px(this, 2));
        e.Graphics.FillRegion(shade, outside);
        e.Graphics.DrawRectangle(outline, selected);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            frame?.Dispose();
        base.Dispose(disposing);
    }
}
