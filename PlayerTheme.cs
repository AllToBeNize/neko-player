using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace NekoPlayer;

internal enum ThemeId { Violet, Graphite, Ocean, Cloud }

internal enum ThemeColor { Stage, Chrome, Sidebar, Raised, Text, Muted }

internal sealed record ThemePalette(ThemeId Id, string Label, bool Dark,
    Color Stage, Color Chrome, Color Sidebar, Color Raised, Color Hover, Color Edge,
    Color Text, Color Muted, Color Inactive, Color Accent, Color AccentTint, Color OnAccent)
{
    internal Color ColorFor(ThemeColor color) => color switch
    {
        ThemeColor.Stage => Stage,
        ThemeColor.Chrome => Chrome,
        ThemeColor.Sidebar => Sidebar,
        ThemeColor.Raised => Raised,
        ThemeColor.Text => Text,
        ThemeColor.Muted => Muted,
        _ => throw new ArgumentOutOfRangeException(nameof(color))
    };
}

internal static class PlayerTheme
{
    internal static IReadOnlyList<ThemePalette> Palettes { get; } =
    [
        Palette(ThemeId.Violet, "夜紫", true, stage: 0x0C0E13, chrome: 0x161920, sidebar: 0x1A1D25,
            raised: 0x262B36, hover: 0x2F3543, edge: 0x343947, text: 0xF3F4F9, muted: 0xA6AEC1,
            inactive: 0x6C7489, accent: 0xB0A4FF, tint: 0x302C4A, onAccent: 0x1B1634),
        Palette(ThemeId.Graphite, "石墨", true, stage: 0x0D0D0E, chrome: 0x1B1B1C, sidebar: 0x202122,
            raised: 0x2C2C2E, hover: 0x373739, edge: 0x454548, text: 0xF6F5F2, muted: 0xB5B3AF,
            inactive: 0x7F7D79, accent: 0xE6B66C, tint: 0x453624, onAccent: 0x2B1B06),
        Palette(ThemeId.Ocean, "海蓝", true, stage: 0x07131E, chrome: 0x102233, sidebar: 0x142A3E,
            raised: 0x1E3850, hover: 0x284965, edge: 0x325675, text: 0xEEF7FF, muted: 0xA5C1D4,
            inactive: 0x7793A7, accent: 0x73D7ED, tint: 0x1B4054, onAccent: 0x082B34),
        Palette(ThemeId.Cloud, "云白", false, stage: 0xEDF1F8, chrome: 0xF8FAFE, sidebar: 0xF1F5FA,
            raised: 0xE4EBF6, hover: 0xD7E3F4, edge: 0xB9C8DF, text: 0x1A2940, muted: 0x475B79,
            inactive: 0x657B98, accent: 0x2B54A5, tint: 0xDCE8FD, onAccent: 0xFFFFFF)
    ];

    private sealed record ColorBinding(ThemeColor? Background, ThemeColor? Foreground);
    private static readonly ConditionalWeakTable<Control, ColorBinding> Bindings = new();

    internal static ThemePalette Current { get; private set; } = Palettes[0];
    internal static Color Chrome => Current.Chrome;
    internal static Color Sidebar => Current.Sidebar;
    internal static Color Raised => Current.Raised;
    internal static Color Hover => Current.Hover;
    internal static Color Edge => Current.Edge;
    internal static Color Text => Current.Text;
    internal static Color Muted => Current.Muted;
    internal static Color Inactive => Current.Inactive;
    internal static Color Accent => Current.Accent;
    internal static Color AccentTint => Current.AccentTint;
    internal static Color OnAccent => Current.OnAccent;

    private static ThemePalette Palette(ThemeId id, string label, bool dark, int stage, int chrome, int sidebar,
        int raised, int hover, int edge, int text, int muted, int inactive, int accent, int tint, int onAccent) =>
        new(id, label, dark, Rgb(stage), Rgb(chrome), Rgb(sidebar), Rgb(raised), Rgb(hover), Rgb(edge),
            Rgb(text), Rgb(muted), Rgb(inactive), Rgb(accent), Rgb(tint), Rgb(onAccent));

    private static Color Rgb(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

    internal static void Select(ThemeId id)
    {
        if (Current.Id == id)
            return;
        Current = Palettes.First(palette => palette.Id == id);
        foreach (Form form in Application.OpenForms)
            Refresh(form);
    }

    internal static T Style<T>(T control, ThemeColor? background = null, ThemeColor? foreground = null) where T : Control
    {
        var binding = new ColorBinding(background, foreground);
        Bindings.Add(control, binding);
        Apply(control, binding);
        return control;
    }

    private static void Apply(Control control, ColorBinding binding)
    {
        if (binding.Background is ThemeColor background)
            control.BackColor = Current.ColorFor(background);
        if (binding.Foreground is ThemeColor foreground)
            control.ForeColor = Current.ColorFor(foreground);
    }

    internal static void Refresh(Control control)
    {
        if (Bindings.TryGetValue(control, out var binding))
            Apply(control, binding);
        if (control is Form { IsHandleCreated: true } form)
            ApplyTitleBar(form);
        if (control.ContextMenuStrip is ContextMenuStrip menu)
            Refresh(menu);
        foreach (Control child in control.Controls)
            Refresh(child);
        control.Invalidate();
    }

    internal static int Px(Control control, int size) => (size * control.DeviceDpi + 48) / 96;

    internal static void ApplyTitleBar(Form form)
    {
        const int immersiveDarkMode = 20;
        const int legacyDarkMode = 19;
        const int captionColor = 35;
        const int textColor = 36;
        int enabled = Current.Dark ? 1 : 0;
        if (DwmSetWindowAttribute(form.Handle, immersiveDarkMode, ref enabled, sizeof(int)) != 0)
            DwmSetWindowAttribute(form.Handle, legacyDarkMode, ref enabled, sizeof(int));
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            int background = ColorTranslator.ToWin32(Current.Chrome);
            int foreground = ColorTranslator.ToWin32(Current.Muted);
            DwmSetWindowAttribute(form.Handle, captionColor, ref background, sizeof(int));
            DwmSetWindowAttribute(form.Handle, textColor, ref foreground, sizeof(int));
        }
    }

    internal static void Glyph(Graphics g, string text, Rectangle bounds, Color color, float points = 11)
    {
        using var font = new Font("Segoe MDL2 Assets", points);
        TextRenderer.DrawText(g, text, font, bounds, color, TextFormatFlags.HorizontalCenter |
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    internal static void FillRounded(Graphics graphics, Rectangle bounds, int radius, Color color)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
        using var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        using var brush = new SolidBrush(color);
        var sampling = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        graphics.FillPath(brush, path);
        graphics.SmoothingMode = sampling;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}

internal static class PlayerGlyph
{
    internal const string Open = "\uE8E5";
    internal const string Play = "\uE768";
    internal const string Pause = "\uE769";
    internal const string Previous = "\uE892";
    internal const string Next = "\uE893";
    internal const string PreviousFrame = "\uE96F";
    internal const string NextFrame = "\uE970";
    internal const string Volume = "\uE767";
    internal const string Mute = "\uE74F";
    internal const string Queue = "\uE8FD";
    internal const string Settings = "\uE713";
    internal const string Search = "\uE721";
    internal const string Fullscreen = "\uE740";
    internal const string Add = "\uE710";
    internal const string More = "\uE712";
    internal const string Video = "\uE714";
}

internal sealed class PlayerButton : Button
{
    private string symbol;
    private bool selected;
    private bool hot;
    private bool down;

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Primary { get; init; }
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Pill { get; init; }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal string Symbol
    {
        get => symbol;
        set
        {
            if (symbol != value)
            {
                symbol = value;
                Invalidate();
            }
        }
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Selected
    {
        get => selected;
        set
        {
            if (selected != value)
            {
                selected = value;
                Invalidate();
            }
        }
    }

    internal PlayerButton(string title, string symbol, int width, Action click)
    {
        this.symbol = symbol;
        AccessibleName = title;
        Size = new Size(width, 36);
        Margin = new Padding(1, 0, 1, 0);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        SetStyle(ControlStyles.OptimizedDoubleBuffer, true);
        MouseEnter += (_, _) => { hot = true; Invalidate(); };
        MouseLeave += (_, _) => { hot = down = false; Invalidate(); };
        MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) { down = true; Invalidate(); } };
        MouseUp += (_, _) => { down = false; Invalidate(); };
        Click += (_, _) => click();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? PlayerTheme.Chrome);
        Color ink = Enabled ? PlayerTheme.Text : PlayerTheme.Inactive;
        Color fill = Color.Transparent;
        if (Primary)
        {
            fill = Enabled ? (down ? PlayerTheme.Muted : hot ? PlayerTheme.Text : PlayerTheme.Accent) : PlayerTheme.Raised;
            ink = Enabled ? PlayerTheme.OnAccent : PlayerTheme.Inactive;
        }
        else if (Enabled && (down || hot || Selected || Pill))
        {
            fill = down || hot ? PlayerTheme.Hover : Selected ? PlayerTheme.AccentTint : PlayerTheme.Raised;
            if (Selected)
                ink = PlayerTheme.Accent;
        }

        Rectangle bounds = ClientRectangle;
        bounds.Inflate(-1, -1);
        if (fill.A > 0)
            PlayerTheme.FillRounded(e.Graphics, bounds, PlayerTheme.Px(this, 8), fill);
        var align = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        if (Text.Length != 0)
            TextRenderer.DrawText(e.Graphics, Text, Font, bounds, ink, align);
        else if (Symbol.Length != 0)
            PlayerTheme.Glyph(e.Graphics, Symbol, bounds, ink, Primary ? 12 : 10.5f);
        if (Focused && ShowFocusCues)
        {
            bounds.Inflate(-2, -2);
            ControlPaint.DrawFocusRectangle(e.Graphics, bounds, ink, fill.A == 0 ? BackColor : fill);
        }
    }
}
