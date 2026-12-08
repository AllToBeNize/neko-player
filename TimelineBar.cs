using System.ComponentModel;

namespace NekoPlayer;

internal sealed class TimelineBar : Control
{
    private int value;
    private bool hot;
    private int maximum = 100;
    private uint cachedFrames;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Maximum
    {
        get => maximum;
        set
        {
            int newMaximum = Math.Max(1, value);
            if (maximum != newMaximum)
            {
                maximum = newMaximum;
                Value = Math.Min(Value, maximum);
                Invalidate();
            }
        }
    }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int SmallChange { get; init; } = 1;
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool IsFrameStrip { get; init; }
    internal bool IsScrubbing { get; private set; }
    internal event EventHandler? DragStarted;
    internal event EventHandler? Dragged;
    internal event EventHandler? DragCanceled;
    internal event EventHandler? SeekRequested;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal uint CachedFrames
    {
        get => cachedFrames;
        set
        {
            if (cachedFrames != value)
            {
                cachedFrames = value;
                Invalidate();
            }
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int Value
    {
        get => value;
        set
        {
            int next = Math.Clamp(value, 0, Maximum);
            if (this.value == next)
                return;
            this.value = next;
            Invalidate();
        }
    }

    internal TimelineBar()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        AccessibleRole = AccessibleRole.Slider;
        TabStop = true;
        Cursor = Cursors.Hand;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        int inset = PlayerTheme.Px(this, 7);
        int width = Math.Max(1, Width - inset * 2);
        if (IsFrameStrip)
            PaintFrameStrip(e.Graphics, inset, width);
        else
            PaintTrack(e.Graphics, inset, width);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -2, -2));
    }

    private void PaintFrameStrip(Graphics graphics, int inset, int width)
    {
        if (!Enabled)
            return;
        for (int frame = 0; frame <= Maximum; frame++)
        {
            bool current = frame == Value;
            bool cached = (CachedFrames & (1u << frame)) != 0;
            int x = inset + (int)Math.Round(width * (double)frame / Maximum);
            int tickWidth = PlayerTheme.Px(this, current ? 3 : 2);
            int tickHeight = PlayerTheme.Px(this, current ? 10 : cached ? 6 : 4);
            var tick = new Rectangle(x - tickWidth / 2, (Height - tickHeight) / 2, tickWidth, tickHeight);
            PlayerTheme.FillRounded(graphics, tick, tickWidth,
                current ? PlayerTheme.Accent : cached ? PlayerTheme.Muted : PlayerTheme.Edge);
        }
    }

    private void PaintTrack(Graphics graphics, int inset, int width)
    {
        int thickness = PlayerTheme.Px(this, 3);
        var track = new Rectangle(inset, (Height - thickness) / 2, width, thickness);
        int fill = (int)Math.Round(width * (double)Value / Maximum);
        PlayerTheme.FillRounded(graphics, track, thickness, PlayerTheme.Edge);
        if (Enabled && fill > 0)
            PlayerTheme.FillRounded(graphics, track with { Width = fill }, thickness, PlayerTheme.Accent);
        if (Enabled)
        {
            int thumb = PlayerTheme.Px(this, hot || IsScrubbing || Focused ? 10 : 7);
            var knob = new Rectangle(track.X + fill - thumb / 2, (Height - thumb) / 2, thumb, thumb);
            PlayerTheme.FillRounded(graphics, knob, thumb, PlayerTheme.Accent);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left)
            return;
        Focus();
        IsScrubbing = true;
        Capture = true;
        DragStarted?.Invoke(this, EventArgs.Empty);
        MoveThumb(e.X);
        Dragged?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (IsScrubbing)
        {
            int previous = Value;
            MoveThumb(e.X);
            if (previous != Value)
                Dragged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!IsScrubbing || e.Button != MouseButtons.Left)
            return;
        MoveThumb(e.X);
        IsScrubbing = false;
        Capture = false;
        SeekRequested?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        if (!Capture && IsScrubbing)
        {
            IsScrubbing = false;
            DragCanceled?.Invoke(this, EventArgs.Empty);
        }
        Invalidate();
        base.OnMouseCaptureChanged(e);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        hot = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        hot = false;
        Invalidate();
    }

    protected override bool IsInputKey(Keys keyData) =>
        keyData is Keys.Left or Keys.Right or Keys.Home or Keys.End || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: Value -= SmallChange; break;
            case Keys.Right: Value += SmallChange; break;
            case Keys.Home: Value = 0; break;
            case Keys.End: Value = Maximum; break;
            default: return;
        }
        e.Handled = true;
        SeekRequested?.Invoke(this, EventArgs.Empty);
    }

    private void MoveThumb(int x)
    {
        int inset = PlayerTheme.Px(this, 7);
        double fraction = Math.Clamp((x - inset) / (double)Math.Max(1, Width - 2 * inset), 0, 1);
        Value = (int)Math.Round(fraction * Maximum);
    }
}
