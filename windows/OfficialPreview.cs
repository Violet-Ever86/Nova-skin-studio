using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace NovaStudio;

// Owned snapshot of the display list. No borrowed pointers escape the bridge.
internal sealed class Display
{
    internal sealed record Box(double[] Rect, double Radius, int Color);
    internal sealed record Hit(double[] Rect, int Action, int Value)
    {
        public bool IsAlternative => Action == 1; // NOVA_ACTION_PIN
    }
    internal sealed record Label(string Text, int Font, double Size, int Color, int Start, int End,
        int Highlight, double X, double Baseline);
    public required double[] Panel { get; init; }
    public required double[] Main { get; init; }
    public required double[] Input { get; init; }
    public required double[] Candidates { get; init; }
    public double[]? Focus { get; init; }
    public int SelectedCharBox { get; init; } = -1;
    public double[]? Backdrop { get; init; }
    public double[]? Divider { get; init; }
    public required int[][] Colors { get; init; }
    public Box[] Links { get; init; } = [];
    public Box[] Boxes { get; init; } = [];
    public Hit[] Hits { get; init; } = [];
    public double[][] Path { get; init; } = [];
    public required Label[] Runs { get; init; }
    public static Rect Bounds(double[] a) => new(a[0], a[1], a[2], a[3]);
}

internal static unsafe partial class Native
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double Measure(nint text, int role, double size, nint user);

    [LibraryImport(Library)]
    private static partial int ns_preview(ProjectHandle project, int scene, nint callback, nint user,
        out nint display, out Bytes json);
    [LibraryImport(Library)]
    private static partial int ns_focus_preview(ProjectHandle project, int scene, int selected, nint callback,
        nint user, out nint display, out Bytes json);
    [LibraryImport(Library)] private static partial void ns_display_release(nint display);

    internal static Display? Layout(StyleData style, int scene, Func<string, int, double, double> width, int selected = -1)
    {
        // Avoid copying, hashing and decoding images for a text-only operation.
        using var project = Create(new Document { Style = style });
        Measure measure = (ptr, role, size, _) =>
        {
            try { return width(Marshal.PtrToStringUTF8(ptr)!, role, size); }
            catch (Exception) { return -1; } // Exceptions cannot cross the C callback.
        };
        var callback = Marshal.GetFunctionPointerForDelegate(measure);
        int status = selected < 0 ? ns_preview(project, scene, callback, 0, out var handle, out var json)
            : ns_focus_preview(project, scene, selected, callback, 0, out handle, out json);
        GC.KeepAlive(measure);
        try
        {
            if (status == 4) return null;
            Check(status);
            return JsonSerializer.Deserialize<Display>(json.Copy(1024 * 1024))
                ?? throw new InvalidDataException("预览排版数据为空。");
        }
        finally { ns_display_release(handle); }
    }
}

internal sealed partial class Preview
{
    private Display? display;
    private (StyleData Style, int Scene, double Dpi, int Candidate)? layoutKey;
    internal Display? Official => display;

    private FormattedText FormatRun(string value, int role, double size, Brush color)
    {
        var text = Run(value, role == 0 ? chinese : mono, size, color);
        if (role == 1) text.SetFontWeight(FontWeights.Medium);
        if (role != 0 || english == chinese) return text;
        static bool Latin(char c) => char.IsAsciiLetterOrDigit(c) ||
            c is >= '\u00c0' and <= '\u024f' and not ('×' or '÷') or >= '\u1e00' and <= '\u1eff';
        for (int i = 0; i < value.Length;)
        {
            if (!Latin(value[i])) { ++i; continue; }
            int start = i++;
            while (i < value.Length && (Latin(value[i]) || value[i] is >= '\u0300' and <= '\u036f')) ++i;
            text.SetFontFamily(english, start, i - start);
        }
        return text;
    }

    private bool LayoutOfficial()
    {
        var key = (doc.Style, scene, VisualTreeHelper.GetDpi(this).PixelsPerDip, previewCandidate);
        if (layoutKey != key)
        {
            try
            {
                display = Native.Layout(doc.Style, scene, (text, role, size) =>
                    FormatRun(text, role, size, Brushes.Black).WidthIncludingTrailingWhitespace, previewCandidate);
            }
            catch (InvalidDataException) { display = null; }
            layoutKey = key;
        }
        if (display == null) return false;
        content = Display.Bounds(display.Panel);
        mainRow = Display.Bounds(display.Main);
        secondRow = Rect.Empty;
        foreach (var hit in display.Hits)
            if (hit.IsAlternative) secondRow.Union(Display.Bounds(hit.Rect));
        return true;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (cuts.Length > 0) Layout(doc);
    }

    private void DrawOfficial(DrawingContext dc, Display view)
    {
        const int Branch = 8, Divider = 15;
        var palette = view.Colors.Select(c =>
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)c[3], (byte)c[0], (byte)c[1], (byte)c[2]));
            brush.Freeze();
            return brush;
        }).ToArray();
        void Boxes(Display.Box[] boxes)
        {
            foreach (var box in boxes)
                dc.DrawRoundedRectangle(palette[box.Color], null, Display.Bounds(box.Rect), box.Radius, box.Radius);
        }
        if (view.Divider is { } d)
            dc.DrawLine(new Pen(palette[Divider], 1), new(d[0], d[2]), new(d[1], d[2]));
        Boxes(view.Links);
        if (view.Path.Length > 0)
        {
            var path = new StreamGeometry();
            using (var stream = path.Open())
            {
                foreach (var p in view.Path)
                {
                    var end = new Point(p[1], p[2]);
                    switch (p[0])
                    {
                        case 0: stream.BeginFigure(end, false, false); break;
                        case 1: stream.LineTo(end, true, false); break;
                        case 2: stream.BezierTo(new(p[3], p[4]), new(p[5], p[6]), end, true, false); break;
                    }
                }
            }
            dc.DrawGeometry(null, new Pen(palette[Branch], 1), path);
        }
        int mark = doc.FocusDecoration == null ? -1 : view.SelectedCharBox;
        if (mark < 0 || mark >= view.Boxes.Length)
        {
            Boxes(view.Boxes);
            DrawFocus(dc, view);
        }
        else
        {
            Boxes(view.Boxes.Where((_, i) => i != mark).ToArray());
            DrawFocus(dc, view);
            Boxes([view.Boxes[mark]]);
        }
        foreach (var run in view.Runs)
        {
            var text = FormatRun(run.Text, run.Font, run.Size, palette[run.Color]);
            if (run.Start >= 0 && run.End > run.Start && run.End <= run.Text.Length)
                text.SetForegroundBrush(palette[run.Highlight], run.Start, run.End - run.Start);
            dc.DrawText(text, new(run.X, run.Baseline - text.Baseline));
        }
    }
}
