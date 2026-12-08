namespace NekoPlayer;

internal sealed class ThemeOption : RadioButton
{
    private readonly ThemePalette palette;
    private bool hot;

    internal ThemeOption(ThemePalette palette)
    {
        this.palette = palette;
        Text = palette.Label;
        Appearance = Appearance.Button;
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        Size = new Size(118, 44);
        Margin = new Padding(3, 0, 7, 0);
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? PlayerTheme.Chrome);
        var bounds = Rectangle.Inflate(ClientRectangle, -1, -1);
        int radius = PlayerTheme.Px(this, 7);
        PlayerTheme.FillRounded(e.Graphics, bounds, radius, Checked ? PlayerTheme.Accent : PlayerTheme.Edge);
        var content = Rectangle.Inflate(bounds, -1, -1);
        PlayerTheme.FillRounded(e.Graphics, content, radius - 1,
            Checked ? PlayerTheme.AccentTint : hot ? PlayerTheme.Hover : PlayerTheme.Raised);

        int sampleWidth = PlayerTheme.Px(this, 36);
        int sampleHeight = PlayerTheme.Px(this, 24);
        var sample = new Rectangle(content.Left + PlayerTheme.Px(this, 8),
            (Height - sampleHeight) / 2, sampleWidth, sampleHeight);
        PlayerTheme.FillRounded(e.Graphics, sample, PlayerTheme.Px(this, 4), palette.Edge);
        sample.Inflate(-1, -1);
        using var stage = new SolidBrush(palette.Stage);
        using var sidebar = new SolidBrush(palette.Sidebar);
        using var footer = new SolidBrush(palette.Chrome);
        using var progress = new SolidBrush(palette.Accent);
        int videoWidth = sample.Width * 2 / 3;
        int footerHeight = Math.Max(2, sample.Height / 4);
        e.Graphics.FillRectangle(stage, sample);
        e.Graphics.FillRectangle(sidebar, sample.Left + videoWidth, sample.Top, sample.Width - videoWidth, sample.Height);
        e.Graphics.FillRectangle(footer, sample.Left, sample.Bottom - footerHeight, videoWidth, footerHeight);
        e.Graphics.FillRectangle(progress, sample.Left + 2, sample.Bottom - footerHeight + 1,
            videoWidth * 2 / 3, Math.Max(1, PlayerTheme.Px(this, 1)));

        int labelLeft = sample.Right + PlayerTheme.Px(this, 9);
        var label = Rectangle.FromLTRB(labelLeft, content.Top, content.Right, content.Bottom);
        TextRenderer.DrawText(e.Graphics, Text, Font, label,
            Checked ? PlayerTheme.Accent : PlayerTheme.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        if (Focused && ShowFocusCues)
            ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(content, -1, -1));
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
}
