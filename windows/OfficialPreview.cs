using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

// Owned snapshot of the display list. No borrowed pointers escape the bridge.
internal sealed class Display
{
    internal sealed record Box(double[] Rect, double Radius, int Color, int Role);
    internal sealed record Stroke(double[] Rect, double Radius, int Color, double Width);
    internal sealed record Chip(double[] Rect, int Tone, bool Focused, bool Pinned);
    internal sealed record Patch(int Image, double[] Source, double[] Destination, double Opacity);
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
    public string ThemeAdvice { get; init; } = "";
    public bool V2 { get; init; }
    public bool Upward { get; init; }
    public double[]? CandidateList { get; init; }
    public Chip[] Chips { get; init; } = [];
    public Stroke[] Strokes { get; init; } = [];
    public Box[] Tints { get; init; } = [];
    public Patch[] Patches { get; init; } = [];
    public int Replaces { get; init; }
    public double[]? Focus { get; init; }
    public double[]? CurrentItem { get; init; }
    public int SelectedCharBox { get; init; } = -1;
    public double[]? Backdrop { get; init; }
    public double[]? Divider { get; init; }
    public required int[][] Colors { get; init; }
    public Box[] Links { get; init; } = [];
    public Box[] Boxes { get; init; } = [];
    public Hit[] Hits { get; init; } = [];
    public double[][] Path { get; init; } = [];
    public required Label[] Runs { get; init; }
    // The candidate card (role 2) and each alternative cell (role 8)
    // share a replacement bit. Generic fills include selection marks.
    internal bool Suppresses(Box box) =>
        box.Role is >= 1 and <= 8 && (Replaces & (1 << (box.Role == 8 ? 2 : box.Role))) != 0;

    public static Rect Bounds(double[] a) => new(a[0], a[1], a[2], a[3]);
}

internal static unsafe partial class Native
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate double Measure(nint text, int role, double size, nint user);

    [StructLayout(LayoutKind.Sequential)]
    private struct PreviewComponent
    {
        internal int Slot, Image, Width, Height;
        internal fixed int Slice[4], Padding[4];
        internal int Opacity;
    }

    [LibraryImport(Library)]
    private static partial int ns_panel_preview(ProjectHandle project, int scene, int selected, int alternative,
        uint enhanced, PreviewComponent* parts, uint count, nint callback, nint user, out nint display, out Bytes json);
    [LibraryImport(Library)] private static partial void ns_display_release(nint display);

    internal static Display? Layout(Document sample, int scene, Func<string, int, double, double> width,
        int selected, int alternative, bool enhanced, Func<string, BitmapSource> image)
    {
        // Avoid copying, hashing and decoding images for a layout operation.
        using var project = Create(new Document { Style = sample.Style });
        PreviewComponent* parts = stackalloc PreviewComponent[Document.ComponentKeys.Length];
        uint count = 0;
        if (sample.Components.Count > 0)
        {
            var ids = new Dictionary<string, int>();
            for (int slot = 0; slot < Document.ComponentKeys.Length; ++slot)
            {
                if (!sample.Components.TryGetValue(Document.ComponentKeys[slot], out var part)) continue;
                var source = image(part.Asset);
                ids.TryAdd(part.Asset, slot);
                ref var p = ref parts[count++];
                p.Slot = slot;
                p.Image = ids[part.Asset];
                p.Width = source.PixelWidth;
                p.Height = source.PixelHeight;
                p.Opacity = part.Opacity;
                for (int i = 0; i < 4; ++i)
                {
                    p.Slice[i] = part.Slice[i];
                    p.Padding[i] = part.Padding[i];
                }
            }
        }
        Measure measure = (ptr, role, size, _) =>
        {
            try { return width(Marshal.PtrToStringUTF8(ptr)!, role, size); }
            catch (Exception) { return -1; } // Exceptions cannot cross the C callback.
        };
        var callback = Marshal.GetFunctionPointerForDelegate(measure);
        int status = ns_panel_preview(project, scene, selected, alternative, enhanced ? 1u : 0u,
            parts, count, callback, 0, out var handle, out var json);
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
    private (StyleData Style, int Scene, double Dpi, int Candidate, int Alternative,
        bool Enhanced, Dictionary<string, ComponentData> Components)? layoutKey;
    private DrawingGroup? componentArt;
    internal Display? Official => display;

    private FormattedText FormatRun(string value, int role, double size, Brush color)
    {
        // NOVA_FONT_LETTER has its own face. Labels and percentages keep font/mono.
        var text = Run(value, role switch { 0 => chinese, 3 => InputFamily, _ => mono }, size, color);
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
        var key = (doc.Style, scene, VisualTreeHelper.GetDpi(this).PixelsPerDip, previewCandidate,
            previewAlternative, Enhanced(doc), doc.Components);
        if (layoutKey != key)
        {
            try
            {
                display = Native.Layout(doc, scene, (text, role, size) =>
                    FormatRun(text, role, size, Brushes.Black).WidthIncludingTrailingWhitespace,
                    previewCandidate, previewAlternative, Enhanced(doc), asset => Original(doc, asset));
            }
            catch (InvalidDataException) { display = null; }
            hoveredCell = null;
            componentArt = display?.Patches.Length > 0 ? PreparePatches(display) : null;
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

    // Freeze the component layer once per layout, including all nine-slice
    // boundaries. Animation ticks reuse it and never trigger a PNG decode.
    private DrawingGroup PreparePatches(Display view)
    {
        var art = new DrawingGroup();
        var tiles = new Dictionary<(int, Int32Rect), BitmapSource>();
        var xs = new SortedSet<double>();
        var ys = new SortedSet<double>();
        using (var dc = art.Open())
        {
            foreach (var patch in view.Patches)
            {
                var dst = Display.Bounds(patch.Destination);
                var src = patch.Source;
                var rect = new Int32Rect((int)src[0], (int)src[1], (int)src[2], (int)src[3]);
                if (!tiles.TryGetValue((patch.Image, rect), out var tile))
                {
                    var asset = doc.Components[Document.ComponentKeys[patch.Image]].Asset;
                    tile = new CroppedBitmap(Original(doc, asset), rect);
                    tile.Freeze();
                    tiles.Add((patch.Image, rect), tile);
                }
                xs.Add(dst.Left);
                xs.Add(dst.Right);
                ys.Add(dst.Top);
                ys.Add(dst.Bottom);
                if (patch.Opacity < 1) dc.PushOpacity(patch.Opacity);
                dc.DrawImage(tile, dst);
                if (patch.Opacity < 1) dc.Pop();
            }
        }
        art.GuidelineSet = new GuidelineSet(xs.ToArray(), ys.ToArray());
        art.Freeze();
        return art;
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        if (cuts.Length > 0) Layout(doc);
    }

    private Display.Box? hoveredCell;

    // Match NovaRenderer::Paint. Only ALT_FILL cells with a matching hit
    // rectangle receive hover, even when a PNG replaces the resting fill.
    internal void HoverAt(Point? point)
    {
        Display.Box? cell = null;
        if (!Dragging && point is { } pos && display is { } view &&
            view.Hits.FirstOrDefault(h => h.Action is 0 or 1 && Screen(Display.Bounds(h.Rect)).Contains(pos)) is { } hit)
            cell = view.Boxes.FirstOrDefault(b => b.Color == 5 && b.Rect.AsSpan().SequenceEqual(hit.Rect));
        if (ReferenceEquals(hoveredCell, cell)) return;
        hoveredCell = cell;
        InvalidateVisual();
    }

    protected override void OnPreviewMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        HoverAt(e.GetPosition(this));
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        HoverAt(null);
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
        void Fill(Display.Box box, double opacity = 1)
        {
            if (opacity < 1) dc.PushOpacity(opacity);
            dc.DrawRoundedRectangle(palette[box.Color], null, Display.Bounds(box.Rect), box.Radius, box.Radius);
            if (opacity < 1) dc.Pop();
        }
        if (view.Divider is { } d)
            dc.DrawLine(new Pen(palette[Divider], 1), new(d[0], d[2]), new(d[1], d[2]));
        foreach (var link in view.Links) Fill(link);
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
        if (componentArt != null) dc.DrawDrawing(componentArt);
        foreach (var tint in view.Tints) Fill(tint, .16);
        // The list target sits over the PNG and resting cell fills, but
        // under hover, highlights, outlines, focus art and text.
        bool onList = doc.Motion?.Target == EffectTarget.CandidateList;
        if (onList)
        {
            foreach (var b in view.Boxes)
                if (b.Role is 2 or 8 && !view.Suppresses(b)) Fill(b);
            DrawMotion(dc);
        }
        int mark = doc.FocusDecoration == null ? -1 : view.SelectedCharBox;
        for (int i = 0; i < view.Boxes.Length; i++)
        {
            if (i == mark) continue;
            var box = view.Boxes[i];
            if (ReferenceEquals(box, hoveredCell)) Fill(box with { Color = 6 });
            else if (!(onList && box.Role is 2 or 8) && !view.Suppresses(box)) Fill(box);
        }
        foreach (var stroke in view.Strokes)
        {
            var rect = Display.Bounds(stroke.Rect);
            if (stroke.Width <= 0 || rect.Width <= stroke.Width || rect.Height <= stroke.Width) continue;
            double half = stroke.Width / 2, radius = Math.Max(0, stroke.Radius - half);
            rect.Inflate(-half, -half);
            dc.DrawRoundedRectangle(null, new Pen(palette[stroke.Color], stroke.Width), rect, radius, radius);
        }
        DrawFocus(dc);
        if (mark >= 0 && mark < view.Boxes.Length) Fill(view.Boxes[mark]);
        foreach (var run in view.Runs)
        {
            var text = FormatRun(run.Text, run.Font, run.Size, palette[run.Color]);
            if (run.Start >= 0 && run.End > run.Start && run.End <= run.Text.Length)
                text.SetForegroundBrush(palette[run.Highlight], run.Start, run.End - run.Start);
            dc.DrawText(text, new(run.X, run.Baseline - text.Baseline));
        }
    }
}
