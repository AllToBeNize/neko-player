namespace NekoPlayer;

internal sealed class SingleLineLabel : Label
{
    protected override void OnPaint(PaintEventArgs e)
    {
        TextFormatFlags align = TextAlign switch
        {
            ContentAlignment.MiddleLeft => TextFormatFlags.Left,
            ContentAlignment.MiddleRight => TextFormatFlags.Right,
            _ => TextFormatFlags.HorizontalCenter
        };
        TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor, align |
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding |
            TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}
