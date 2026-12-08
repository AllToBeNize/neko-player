using System.ComponentModel;
using System.Globalization;

namespace NekoPlayer;

internal sealed class StepInput : UserControl
{
    private readonly decimal minimum;
    private readonly decimal maximum;
    private readonly decimal increment;
    private readonly int decimals;
    private readonly TextBox entry;

    internal StepInput(string label, decimal minimum, decimal maximum, decimal increment, int decimals = 0)
    {
        this.minimum = minimum;
        this.maximum = maximum;
        this.increment = increment;
        this.decimals = decimals;
        TabStop = false;
        Size = new Size(156, 34);
        Anchor = AnchorStyles.Right;
        PlayerTheme.Style(this, ThemeColor.Raised, ThemeColor.Text);

        var cells = new TableLayoutPanel
        {
            ColumnCount = 3, RowCount = 1, Dock = DockStyle.Fill, Padding = new Padding(2)
        };
        cells.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        cells.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cells.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34));
        entry = PlayerTheme.Style(new TextBox
        {
            AccessibleName = label, BorderStyle = BorderStyle.None, TextAlign = HorizontalAlignment.Center,
            Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(4, 0, 4, 0), MaxLength = 16
        }, ThemeColor.Raised, ThemeColor.Text);
        var minus = new PlayerButton("减小" + label, "", 30, () => Adjust(-increment))
        {
            Text = "−", Size = new Size(30, 28), Anchor = AnchorStyles.None
        };
        var plus = new PlayerButton("增大" + label, "", 30, () => Adjust(increment))
        {
            Text = "+", Size = new Size(30, 28), Anchor = AnchorStyles.None
        };
        entry.KeyDown += (_, e) =>
        {
            if (e.KeyCode is not (Keys.Up or Keys.Down))
                return;
            Adjust(e.KeyCode == Keys.Up ? increment : -increment);
            e.SuppressKeyPress = true;
        };
        cells.Controls.Add(minus, 0, 0);
        cells.Controls.Add(entry, 1, 0);
        cells.Controls.Add(plus, 2, 0);
        Controls.Add(cells);
        Value = minimum;
    }

    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal decimal Value
    {
        get
        {
            if (!TryValue(out decimal value) || value < minimum || value > maximum)
                throw new InvalidDataException($"「{entry.AccessibleName}」范围为 {minimum} 到 {maximum}。");
            if (decimal.Round(value, decimals) != value)
                throw new InvalidDataException($"请检查「{entry.AccessibleName}」的小数位数。");
            return value;
        }
        set => entry.Text = value.ToString("F" + decimals, CultureInfo.CurrentCulture);
    }

    private bool TryValue(out decimal value)
    {
        const NumberStyles style = NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite |
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        return decimal.TryParse(entry.Text, style, CultureInfo.CurrentCulture, out value) ||
            decimal.TryParse(entry.Text, style, CultureInfo.InvariantCulture, out value);
    }

    private void Adjust(decimal amount)
    {
        decimal current = TryValue(out var value) ? Math.Clamp(value, minimum, maximum) : minimum;
        Value = Math.Clamp(current + amount, minimum, maximum);
    }
}
