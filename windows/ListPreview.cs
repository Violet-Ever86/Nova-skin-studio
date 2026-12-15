using System.Windows;
using System.Windows.Media;

namespace NovaStudio;

internal sealed partial class Preview
{
    internal const int ListScene = 4, SettingsScene = 5;
    private bool ListMode => scene is ListScene or SettingsScene;
    private double RowHeight => Math.Ceiling(fontSize * doc.Style.RowHeight);
    private const double RowPadding = 6, LabelGap = 4, PreeditGap = 6;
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
    private double PreeditHeight => scene == SettingsScene ? RowHeight + PreeditGap : 0;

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
            Run((i + 1).ToString(), english, small, dim),
            Run(word, chinese, fontSize, Palette(i == 0 ? "chip_text" : "text", "#F2FAFF")),
            scene == SettingsScene && i == 2 ? Run("nǐ", english, small, dim) : null)).ToArray();
        listWidth = entries.Max(row => row.Width);
        double width = scene == SettingsScene ? Math.Max(listWidth, Math.Ceiling(
            Run(SettingsInput, InputFamily, fontSize, dim).Width)) : listWidth;
        return new Rect(0, 0, width + 2 * edge, PreeditHeight + RowHeight * entries.Length + 2 * edge);
    }

    private FontFamily InputFamily => scene == SettingsScene && string.IsNullOrEmpty(doc.Style.Font?.Mono)
        ? chinese : english;

    private static Brush SkinColor(string value)
    {
        // The skin stores #RRGGBBAA. WPF expects #AARRGGBB.
        return Brush(value.Length == 9 ? "#" + value[7..] + value[1..7] : value);
    }

    private void DrawPreedit(DrawingContext dc, string input, double edge, double width)
    {
        var color = doc.Frame?.Pinyin is { } pinyin ? SkinColor(pinyin) : Palette("text", "#F2FAFF");
        double size = scene == SettingsScene ? fontSize : Math.Round(fontSize * 0.9);
        var text = Run(input, InputFamily, size, color);
        dc.DrawText(text, new(edge, edge + RowHeight / 2 + 0.38 * size - text.Baseline));
        if (doc.Frame?.Divider is { } divider)
        {
            double y = edge + RowHeight + PreeditGap / 2;
            dc.DrawLine(new Pen(SkinColor(divider), 1), new(edge, y), new(edge + width, y));
        }
    }

    private void DrawList(DrawingContext dc)
    {
        double edge = Math.Min(256, doc.Style.Edge);
        if (scene == SettingsScene) DrawPreedit(dc, SettingsInput, edge, content.Width - 2 * edge);
        double top = edge + PreeditHeight;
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
