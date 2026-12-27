using System.Reflection;
using System.Runtime.InteropServices;

namespace ForeverBar.Uploader;

internal static class UploaderTheme
{
    // Colors follow the ForeverBar menu's original gold/cream/black palette.
    public static readonly Color Background = Color.FromArgb(17, 14, 11);
    public static readonly Color Panel = Color.FromArgb(28, 24, 19);
    public static readonly Color Input = Color.FromArgb(13, 11, 9);
    public static readonly Color Border = Color.FromArgb(104, 80, 41);
    public static readonly Color Gold = Color.FromArgb(245, 196, 94);
    public static readonly Color Bright = Color.FromArgb(247, 242, 227);
    public static readonly Color Muted = Color.FromArgb(183, 180, 169);
    public static readonly Color Green = Color.FromArgb(115, 224, 163);
    public static readonly Color Amber = Color.FromArgb(245, 183, 100);

    public static Icon LoadIcon()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ForeverBar.Icon")
            ?? throw new InvalidOperationException("ForeverBar icon resource missing.");
        using var icon = new Icon(stream);
        return (Icon)icon.Clone();
    }
    public static Image LoadLogo()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ForeverBar.Logo")
            ?? throw new InvalidOperationException("ForeverBar logo resource missing.");
        using var original = Image.FromStream(stream);
        return new Bitmap(original);
    }

    public static void StyleButton(Button button, bool primary = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.BorderColor = primary ? Gold : Border;
        button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(255, 215, 132) : Color.FromArgb(66, 51, 30);
        button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(219, 169, 75) : Color.FromArgb(84, 63, 34);
        button.BackColor = primary ? Gold : Color.FromArgb(47, 37, 24);
        button.ForeColor = primary ? Background : Bright;
        button.UseVisualStyleBackColor = false;
        button.Padding = new Padding(9, 3, 9, 3);
        button.MinimumSize = new Size(0, 34);
        button.Cursor = Cursors.Hand;
    }

    public static void StyleCheck(CheckBox box)
    {
        box.ForeColor = Bright;
        box.BackColor = Panel;
        box.FlatStyle = FlatStyle.Flat;
        box.FlatAppearance.BorderColor = Gold;
        box.FlatAppearance.CheckedBackColor = Color.FromArgb(89, 68, 34);
        box.UseVisualStyleBackColor = false;
        box.Margin = new Padding(0, 5, 0, 0);
        box.Anchor = AnchorStyles.Left;
    }

    public static Label Label(string value, Color color, float size = 10, FontStyle style = FontStyle.Regular)
        => new() { Text = value, ForeColor = color, AutoSize = true, Font = new Font("Segoe UI", size, style),
            Margin = Padding.Empty, Anchor = AnchorStyles.Left };

    public static TableLayoutPanel Table(int columns, Color background)
    {
        var table = new TableLayoutPanel
        {
            ColumnCount = columns, Dock = DockStyle.Fill, BackColor = background, Margin = Padding.Empty,
            Padding = Padding.Empty, AutoScroll = false
        };
        if (columns == 1) table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        return table;
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void DarkTitleBar(Form form)
    {
        try
        {
            int value = 1;
            if (DwmSetWindowAttribute(form.Handle, 20, ref value, sizeof(int)) != 0)
                DwmSetWindowAttribute(form.Handle, 19, ref value, sizeof(int));
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
    }

    internal sealed class Card : System.Windows.Forms.Panel
    {
        public Card()
        {
            BackColor = UploaderTheme.Panel;
            Dock = DockStyle.Fill;
            Padding = new Padding(15, 11, 15, 11);
            Margin = new Padding(0, 0, 0, 10);
            SetStyle(ControlStyles.ResizeRedraw, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using var pen = new Pen(UploaderTheme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, Math.Max(0, Width - 1), Math.Max(0, Height - 1));
        }
    }
}
