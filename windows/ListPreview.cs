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
    private bool WithInput => scene is 1 or 3 or SettingsScene;
    private bool Pinned => Rows.Fixed && WithInput;
    private bool Below => scene == 3 && !Pinned;
    private double InputSize => Rows.Size > 0 ? Rows.Size * 96.0 / 72 :
        scene == SettingsScene ? fontSize : Math.Round(fontSize * .9, MidpointRounding.AwayFromZero);
    private double InputHeight => Rows.Size == 0 ? RowHeight : Math.Ceiling(InputSize * doc.Style.RowHeight);
    private double EdgeSize => Math.Min(256, doc.Style.Edge);
    private double InputX => Pinned ? Rows.X : EdgeSize;
    private double InsetY => Pinned ? Rows.Y : EdgeSize;
    private double WordX => InputX + (Pinned ? Rows.CandidateX : 0);
    private double ChipHeight => Math.Ceiling(fontSize * doc.Style.ChipHeight);
    internal Point InputOrigin => new(InputX, InsetY + (Below ? ChipHeight + Rows.Gap : 0));
    internal Point CandidateOrigin => new(WordX, InsetY + (WithInput && !Below ? InputHeight + Rows.Gap : 0));

    internal Point DefaultInputOrigin()
    {
        if (scene is not (1 or 3 or SettingsScene))
        {
            var sample = new Preview();
            sample.Set(doc, -2, 1, false);
            return sample.DefaultInputOrigin();
        }
        return new(Math.Clamp(EdgeSize - Frame.Left, 0, 512), Math.Clamp(EdgeSize - Frame.Top, 0, 512));
    }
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
            Run((i + 1).ToString(), english, small, dim),
            Run(word, chinese, fontSize, Palette(i == 0 ? "chip_text" : "text", "#F2FAFF")),
            scene == SettingsScene && i == 2 ? Run("nǐ", english, small, dim) : null)).ToArray();
        listWidth = entries.Max(row => row.Width);
        double right = WordX + listWidth;
        if (scene == SettingsScene)
            right = Math.Max(right, InputX + Math.Ceiling(Run(SettingsInput, InputFamily, InputSize, dim).Width));
        return new Rect(0, 0, right + edge, CandidateOrigin.Y + RowHeight * entries.Length + edge);
    }

    private FontFamily InputFamily => scene == SettingsScene && string.IsNullOrEmpty(doc.Style.Font?.Mono)
        ? chinese : english;

    private static Brush SkinColor(string value)
    {
        // The skin stores #RRGGBBAA. WPF expects #AARRGGBB.
        return Brush(value.Length == 9 ? "#" + value[7..] + value[1..7] : value);
    }

    private void DrawPreedit(DrawingContext dc, string input)
    {
        var color = doc.Frame?.Pinyin is { } pinyin ? SkinColor(pinyin) : Palette("text", "#F2FAFF");
        var text = Run(input, InputFamily, InputSize, color);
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
        if (doc.Frame?.Divider is { } divider)
        {
            double y = (Below ? p.Y : CandidateOrigin.Y) - Rows.Gap / 2.0;
            dc.DrawLine(new Pen(SkinColor(divider), 1), new(EdgeSize, y), new(content.Width - EdgeSize, y));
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
