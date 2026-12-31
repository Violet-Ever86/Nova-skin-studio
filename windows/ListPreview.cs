using System.Windows;
using System.Windows.Media;

namespace NovaStudio;

internal sealed partial class Preview
{
    internal const int ListScene = 4, SettingsScene = 5;
    private bool ListMode => scene is ListScene or SettingsScene;
    private double RowHeight => Math.Ceiling(fontSize * doc.Style.RowHeight);
    private const double RowPadding = 6, LabelGap = 4;
    private InputRows Rows => doc.Style.Rows;
    private bool WithInput => scene is 1 or 3 or SettingsScene or 6 or 7;
    private bool Below => scene == 3 && !Rows.Fixed;
    private double InputSize => (Rows.Size > 0 ? Rows.Size :
        Math.Round((doc.Style.Font?.Size ?? 15) * .9, MidpointRounding.AwayFromZero)) * 96.0 / 72;
    private double InputHeight => Math.Ceiling(InputSize * doc.Style.RowHeight);
    private double EdgeSize => doc.Style.Edge;
    private double InputX => EdgeSize;
    private double WordX => EdgeSize;
    private double ChipHeight => Math.Ceiling(fontSize * doc.Style.ChipHeight);
    internal Point InputOrigin => display != null ? Display.Bounds(display.Input).TopLeft : new(InputX, EdgeSize + (Below ? ChipHeight + Rows.Gap : 0));
    internal Point CandidateOrigin => display != null ? Display.Bounds(display.Candidates).TopLeft : new(WordX, EdgeSize + (WithInput && !Below ? InputHeight + Rows.Gap : 0));
    private string SampleInput => "xing" + (doc.Style.Elements.Separator switch
    {
        "none" => "", "apostrophe" => "'", "dot" => "·", _ => " "
    }) + "yu";

    private static readonly string[] Browsing = ["我们明天", "我们名天", "我们明填", "我们名填", "我们明添"];
    private static readonly string[] Settings = ["你好", "拟好", "你"];
    private const string SettingsInput = "nihk";

    private sealed record Entry(FormattedText Label, FormattedText Word, FormattedText? Comment)
    {
        public double WordX => RowPadding + Math.Ceiling(Label.Width) + LabelGap;
        public double WordEnd => WordX + Math.Ceiling(Word.Width);
        public double Width => WordEnd + RowPadding + (Comment == null ? 0 : LabelGap + Math.Ceiling(Comment.Width));
    }
    private Entry[] entries = [];
    private double listWidth;

    private FormattedText Run(string text, FontFamily family, double size, Brush brush)
    {
        var result = Text(text, size, brush);
        result.SetFontFamily(family);
        return result;
    }

    // The ordinary list uses one shared width and the theme row height.
    // Only the settings sample includes a separate preedit row.
    private Rect LayoutList(int edge)
    {
        var dim = Palette("dim", "#A4C3DA");
        double small = Math.Round(fontSize * 0.68, MidpointRounding.AwayFromZero);
        var sample = scene == SettingsScene ? Settings : Browsing;
        entries = sample.Select((word, i) => new Entry(
            Run((i + 1).ToString(), mono, small, dim),
            Run(word, chinese, fontSize, Palette(i == 0 ? "chip_text" : "text", "#F2FAFF")),
            scene == SettingsScene && i == 2 ? Run("nǐ", english, small, dim) : null)).ToArray();
        listWidth = entries.Max(row => row.Width);
        double right = WordX + listWidth;
        if (scene == SettingsScene)
            right = Math.Max(right, InputX + Math.Ceiling(Run(SettingsInput, InputFamily, InputSize, dim).Width));
        return new Rect(0, 0, right + edge, CandidateOrigin.Y + RowHeight * entries.Length + edge);
    }

    private FontFamily InputFamily { get; set; } = new("Consolas");

    private static Brush SkinColor(string value)
    {
        // The skin stores #RRGGBBAA. WPF expects #AARRGGBB.
        return Brush(value.Length == 9 ? "#" + value[7..] + value[1..7] : value);
    }

    private void DrawPreedit(DrawingContext dc, string input)
    {
        var color = Palette("preedit", doc.Style.Colors.GetValueOrDefault("text", "#F2FAFF"));
        var text = Run(input, InputFamily, InputSize, color);
        if (scene != SettingsScene && input.Length == 7) text.SetForegroundBrush(Palette("dim", "#A4C3DA"), 4, 1);
        var p = InputOrigin;
        if (scene != SettingsScene)
        {
            int pad = Math.Min(256, doc.Style.ChipPadding);
            dc.DrawRoundedRectangle(Palette("alt_fill", "#203853"), null,
                new Rect(p.X, p.Y, Math.Ceiling(text.Width) + 2 * pad, InputHeight),
                doc.Style.ChipRadius, doc.Style.ChipRadius);
            p.X += pad;
        }
        dc.DrawText(text, new(p.X, p.Y + InputHeight / 2 + 0.38 * InputSize - text.Baseline));
        if (doc.Style.Elements.Divider == "line")
        {
            double y = (Below ? p.Y : CandidateOrigin.Y) - Rows.Gap / 2.0;
            var ink = Palette("divider", doc.Style.Colors.GetValueOrDefault("branch", "#6994B1"));
            dc.DrawLine(new Pen(ink, 1), new(EdgeSize, y), new(mainRow.Width - EdgeSize, y));
        }
    }

    private void DrawList(DrawingContext dc)
    {
        double edge = WordX;
        if (scene == SettingsScene) DrawPreedit(dc, SettingsInput);
        double top = CandidateOrigin.Y;
        dc.DrawRoundedRectangle(Palette("blue", "#3260A0"), null, new Rect(edge, top, listWidth, RowHeight),
            doc.Style.ChipRadius, doc.Style.ChipRadius);
        foreach (var row in entries)
        {
            double line = top + RowHeight / 2 + 0.38 * fontSize;
            dc.DrawText(row.Label, new(edge + RowPadding, line - row.Label.Baseline));
            dc.DrawText(row.Word, new(edge + row.WordX, line - row.Word.Baseline));
            if (row.Comment is { } note) dc.DrawText(note, new(edge + row.WordEnd + LabelGap, line - note.Baseline));
            top += RowHeight;
        }
    }
}
