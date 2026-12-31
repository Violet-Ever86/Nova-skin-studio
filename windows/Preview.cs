using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

internal sealed partial class Preview : FrameworkElement
{
    public enum Tool { None, Move, Rotate, Mirror, Scale, Top, Bottom }
    private sealed record Gesture(Document Start, int Index, Tool Tool, Point Mouse, Rect Bounds, double Zoom);
    private Gesture? gesture;
    private readonly Dictionary<string, (BitmapSource Bitmap, byte MaxAlpha)> originals = [];
    private (string Asset, int X, int Y, int W, int H, Sampling Mode, int[]? Slice)? recipe;
    private readonly List<(BitmapSource Image, int X, int Y)> slices = [];
    private static readonly Brush Teal = Brush("#087B72"), Violet = Brush("#7151D7");
    private static readonly Typeface Face = new("Microsoft YaHei UI");
    private Document doc = new();
    private double[] cuts = [];
    private Rect[] layers = [];
    private Placement[] placements = [];
    private readonly record struct Placement(Rect First, double Step, int Copies)
    {
        internal Rect At(int i) => Rect.Offset(First, i * Step, 0);
    }
    internal int Copies(int index) => placements[index].Copies;
    internal Rect Instance(int index, int copy) => placements[index].At(copy);
    private Rect content, mainRow, secondRow;
    private double fontSize;
    private FontFamily chinese = Face.FontFamily, english = Face.FontFamily, mono = new("Consolas");
    internal int[] Insets { get; private set; } = [];
    internal Rect AlternativeRegion => secondRow;
    internal bool PredictionCrossesFrame => (doc.Frame ?? doc.Frameless)?.Layout == "layered" &&
        display != null && display.Hits.Any(h => h.IsAlternative &&
            Frame.IntersectsWith(Display.Bounds(h.Rect)) && !Frame.Contains(Display.Bounds(h.Rect)));
    internal Rect MainRegion => mainRow;
    internal Rect PanelRegion => content;
    private Point origin;
    private double zoom;
    private int selected = -1, scene;
    private bool clipRight;
    internal Rect Frame { get; private set; }
    internal Rect[] Layers => layers;
    internal bool Dragging => gesture != null;
    internal double Zoom => zoom;
    internal int Decodes { get; private set; }
    internal event Action<int>? SelectionChanged;
    internal event Action<string>? ComponentPicked;
    internal event Action<Document>? Edited;
    internal event Action<string>? Info;

    public Preview()
    {
        Focusable = true;
        InitPlayback();
        ClipToBounds = true;
        RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
    }

    internal void Set(Document next, int index, int scenario, bool clip)
    {
        if (next.FocusDecoration != doc.FocusDecoration || scene != scenario || Enhanced(next) != Enhanced(doc))
        {
            previewCandidate = -1;
            previewAlternative = 0;
            ResetFocusPlayer();
        }
        if (next.Motion != doc.Motion || scene != scenario) RestartPlayback();
        selected = index;
        scene = scenario;
        clipRight = clip;
        foreach (var key in originals.Keys.Where(x => !next.Assets.ContainsKey(x)).ToArray()) originals.Remove(key);
        Layout(next);
    }

    internal BitmapSource Original(Document next, string key)
    {
        if (!originals.TryGetValue(key, out var image))
        {
            var bitmap = Native.Pixels(next.Assets[key], out byte alpha);
            image = (bitmap, alpha);
            originals.Add(key, image);
            Decodes++;
        }
        return image.Bitmap;
    }

    private bool VisibleLayer(LayerData layer) => originals[layer.Asset].MaxAlpha * layer.Opacity >= 0.5;

    private void Layout(Document next)
    {
        doc = next;
        var font = doc.Style.Font ?? new();
        chinese = SystemFontsList.Resolve(font.Face, "Microsoft YaHei UI");
        mono = SystemFontsList.Resolve(font.Mono, "Consolas");
        InputFamily = SystemFontsList.Find(font.PreeditFace)?.Family ?? mono;
        english = SystemFontsList.Find(font.Latin)?.Family ?? chinese;
        fontSize = font.Size * 96 / 72;
        if (!LayoutOfficial()) LayoutFallback();
        var f = doc.Frame;
        var geometry = f ?? doc.Frameless;
        var target = geometry?.Layout == "layered" ? mainRow : content;
        var p = Insets = Clearance.Resolve(doc, key => Original(doc, key));
        var size = f == null ? default : f.Slice is { } cutsIn
            ? (Width: f.Corner[2], Height: f.Corner[3], DX: cutsIn[0], DY: cutsIn[1])
            : Native.SampleSize(f.Corner, f.Recipe);
        int w = size.DX, h = size.DY;
        int goal = geometry?.Height ?? 0;
        cuts = Native.FramePlan(target.X, target.Y, target.Width, target.Height,
            Math.Min(256, p[0]), Math.Min(256, p[1]), Math.Min(256, p[2]), Math.Min(256, p[3]), geometry?.MinWidth ?? 0, goal,
            w, h, f?.Slice?[2] ?? w, f?.Slice?[3] ?? h);
        Frame = new Rect(cuts[0], cuts[4], cuts[3] - cuts[0], cuts[7] - cuts[4]);
        if (display == null && scene is 2 or 7 && geometry?.Layout == "layered" && secondRow.Top < Frame.Bottom + 12)
        {
            secondRow.Y = Frame.Bottom + 12;
            content = Rect.Union(mainRow, secondRow);
        }
        if (f == null) { recipe = null; slices.Clear(); }
        else if (recipe != (f.Asset, f.Corner[0], f.Corner[1], f.Corner[2], f.Corner[3], f.Recipe, f.Slice))
        {
            var image = f.Slice == null ? Native.Sample(doc.Assets[f.Asset], f.Corner, f.Recipe) : Original(doc, f.Asset);
            Decodes++;
            int[] xs = [0, w, size.Width - (f.Slice?[2] ?? w), size.Width], ys = [0, h, size.Height - (f.Slice?[3] ?? h), size.Height];
            slices.Clear();
            for (int y = 0; y < 3; y++)
            for (int x = 0; x < 3; x++)
            {
                var rect = new Int32Rect(xs[x], ys[y], xs[x + 1] - xs[x], ys[y + 1] - ys[y]);
                if (rect.Width == 0 || rect.Height == 0) continue;
                var tile = new CroppedBitmap(image, rect);
                tile.Freeze();
                slices.Add((tile, x, y));
            }
            recipe = (f.Asset, f.Corner[0], f.Corner[1], f.Corner[2], f.Corner[3], f.Recipe, f.Slice);
        }
        placements = doc.Layers.Select(l => Place(l, Frame, Original(doc, l.Asset))).ToArray();
        layers = placements.Select(p => p.First).ToArray();
        InvalidateVisual();
    }

    private void LayoutFallback()
    {
        secondRow = Rect.Empty;
        int pad = Math.Min(256, doc.Style.ChipPadding);
        int edge = Math.Min(256, doc.Style.Edge);
        double rowHeight = RowHeight + 2 * edge;
        double width = Math.Ceiling((scene == 0 ? 2 : 9) * fontSize) + 4 * pad + 2 * edge;
        if (ListMode)
        {
            // An ordinary list has no main block. Even layered frames contain every row.
            mainRow = content = LayoutList(edge);
        }
        else if (WithInput)
        {
            var inputWidth = Math.Ceiling(Run(SampleInput, InputFamily, InputSize, Teal).Width) + 2 * pad;
            width = Math.Max(width + WordX - edge, InputX + inputWidth + edge);
            double firstHeight = 2 * edge + InputHeight + Rows.Gap + ChipHeight;
            mainRow = content = new Rect(0, 0, width, firstHeight);
            if (scene == 6)
            {
                secondRow = new Rect(0, firstHeight + 8 - edge, width * .62, ChipHeight + 2 * edge);
                mainRow = content = Rect.Union(mainRow, secondRow);
            }
            if (scene == 7)
            {
                secondRow = new Rect(width / 3, firstHeight + 12, width, RowHeight + 2 * edge);
                content = Rect.Union(mainRow, secondRow);
            }
        }
        else if (scene == 8)
        {
            mainRow = content = new Rect(0, 0, Math.Ceiling(fontSize * 6) + 2 * edge, rowHeight);
        }
        else
        {
            content = new Rect(0, 0, width, scene == 0 ? rowHeight : 2 * rowHeight + 16);
            mainRow = new Rect(0, 0, scene == 0 ? width : width - 40, rowHeight);
            secondRow = new Rect(0, rowHeight + 16, width, rowHeight);
        }
    }

    private static Placement Place(LayerData l, Rect frame, BitmapSource image)
    {
        double[] a = Native.DecorationPlan(frame.X, frame.Y, frame.Width, frame.Height,
            image.PixelWidth, image.PixelHeight, l.Angle, l.Scale, l.X, l.Y,
            l.Side switch { "left" => 0, "right" => 1, "top" => 2, _ => 3 },
            l.Align switch { "start" => 0, "center" => 1, "end" => 2, "repeat" => 3, "space-between" => 4, _ => 5 },
            l.Spacing, l.Count);
        return new(new Rect(a[0], a[1], a[2], a[3]), a[4], (int)a[5]);
    }

    internal (string Side, string Align) NearestCorner(int index)
    {
        var center = Center(layers[index]);
        var pivot = Center(Frame);
        return (center.X < pivot.X ? "left" : "right", center.Y < pivot.Y ? "start" : "end");
    }

    internal LayerData Reanchor(int index, string side, string align)
    {
        var layer = doc.Layers[index];
        if (side is "left" or "right" && align is "repeat" or "space-between" or "stretch") align = "start";
        if (layer.Side == side && layer.Align == align) return layer;
        var next = layer with { Side = side, Align = align, X = 0, Y = 0 };
        var basis = Place(next, Frame, originals[layer.Asset].Bitmap).First;
        var delta = layers[index].TopLeft - basis.TopLeft;
        return next with { X = next.Distributed && layer.Align != align ? 0 : delta.X, Y = delta.Y };
    }

    private static SolidColorBrush Brush(string hex)
    {
        var result = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        result.Freeze();
        return result;
    }
    private Brush Palette(string name, string fallback) => SkinColor(doc.Style.Colors.GetValueOrDefault(name, fallback));
    private FormattedText Text(string value, double size, Brush brush) => new(value,
        CultureInfo.GetCultureInfo("zh-CN"), FlowDirection.LeftToRight, Face, size, brush,
        VisualTreeHelper.GetDpi(this).PixelsPerDip);
    private static Point Center(Rect r) => new(r.Left + r.Width / 2, r.Top + r.Height / 2);
    internal Point Screen(Point p) => origin + (Vector)p * zoom;
    private Rect Screen(Rect r) => new(Screen(r.TopLeft), Screen(r.BottomRight));

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (cuts.Length == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        if (!Dragging)
        {
            var fit = Rect.Union(content, Frame);
            if (componentArt != null) fit.Union(componentArt.Bounds);
            if (doc.Motion is { } motion && MotionBounds is { Width: > 0, Height: > 0 } bounds)
                fit.Union(motion.Sample(bounds, 0, 0, Upward).Destination);
            // Keep the selection handles reachable even when opacity is zero.
            for (int i = 0; i < layers.Length; ++i)
            {
                if (i != selected && (!VisibleLayer(doc.Layers[i]) || Copies(i) == 0)) continue;
                fit.Union(layers[i]);
                if (Copies(i) > 1) fit.Union(Instance(i, Copies(i) - 1));
            }
            zoom = Math.Max(0.000001, Math.Min(4, Math.Min((ActualWidth - (Compact ? 22 : 88)) / fit.Width,
                (ActualHeight - (Compact ? 16 : 122)) / fit.Height)));
            origin = new Point(ActualWidth / 2, ActualHeight / 2) - (Vector)Center(fit) * zoom;
        }
        dc.PushTransform(new MatrixTransform(zoom, 0, 0, zoom, origin.X, origin.Y));
        double boundary = Math.Max(content.Right, Frame.Right + 5);
        if (clipRight)
        {
            double left = -origin.X / zoom;
            dc.PushClip(new RectangleGeometry(new Rect(left, -origin.Y / zoom,
                Math.Max(0, boundary - left), ActualHeight / zoom)));
        }
        DrawLayers(dc, "background");
        if (doc.Frame == null)
        {
            var mode = doc.Style.Elements.Backdrop;
            if (display?.Backdrop is { } back)
            {
                var c = display.Colors[7];
                var fill = new SolidColorBrush(Color.FromArgb((byte)c[3], (byte)c[0], (byte)c[1], (byte)c[2]));
                dc.DrawRoundedRectangle(fill, null, Display.Bounds(back), doc.Style.CardRadius, doc.Style.CardRadius);
            }
            else if (display == null && (mode != "auto" || ListMode || scene == 8))
                dc.DrawRoundedRectangle(Palette("card", "#15263D"), null, mode == "main_row" ? mainRow : content,
                    doc.Style.CardRadius, doc.Style.CardRadius);
        }
        else
        {
            dc.PushGuidelineSet(new GuidelineSet(cuts[..4], cuts[4..]));
            foreach (var (image, x, y) in slices)
            {
                var tile = new Rect(new Point(cuts[x], cuts[y + 4]), new Point(cuts[x + 1], cuts[y + 5]));
                if (tile.Width > 0 && tile.Height > 0) dc.DrawImage(image, tile);
            }
            dc.Pop();
        }
        // Skin v1 decorations stay under text. Only v2 puts foreground
        // decorations above the component layer and text.
        if (!doc.UsesSkinV2) DrawLayers(dc, "foreground");
        BeginEffects();
        if (doc.Motion?.Target != EffectTarget.CandidateList) DrawMotion(dc);
        if (display != null) DrawOfficial(dc, display);
        else if (ListMode) DrawList(dc);
        else if (WithInput)
        {
            DrawPreedit(dc, SampleInput);
            var chips = new Rect(WordX - EdgeSize, CandidateOrigin.Y - EdgeSize,
                mainRow.Width - WordX + EdgeSize, ChipHeight + 2 * EdgeSize);
            DrawRow(dc, chips, "星语 Nova", "星空", true);
            if (scene == 6) DrawRow(dc, secondRow, "的", "皮肤", false);
            if (scene == 7)
            {
                DrawBranch(dc);
                dc.DrawRoundedRectangle(Palette("alt_fill", "#203853"), null, secondRow, 5, 5);
                DrawRow(dc, secondRow, "星语输入法", "星语皮肤工坊", false);
            }
        }
        else if (scene == 8)
        {
            var message = Run("已切换至全拼", chinese, fontSize, Palette("text", "#F2FAFF"));
            dc.DrawText(message, new(EdgeSize, Center(content).Y - message.Height / 2));
        }
        else
        {
            if (scene >= 2)
            {
                DrawBranch(dc);
                if ((doc.Frame ?? doc.Frameless)?.Layout == "layered") dc.DrawRoundedRectangle(Palette("alt_fill", "#203853"), null, secondRow, 5, 5);
                DrawRow(dc, secondRow, "3  星河", "4  星光", false);
            }
            DrawRow(dc, mainRow, scene == 0 ? "a" : "1  星语", scene == 0 ? "安" : "2  星", true);
        }
        if (doc.UsesSkinV2) DrawLayers(dc, "foreground");
        EndEffects();
        if (clipRight) dc.Pop();
        dc.Pop();
        if (clipRight)
        {
            double x = Screen(new Point(boundary, 0)).X;
            dc.DrawLine(new Pen(Brush("#CB8032"), 1) { DashStyle = DashStyles.Dash }, new(x, 8), new(x, ActualHeight - 8));
        }
        DrawHandles(dc);
    }

    private void DrawBranch(DrawingContext dc)
    {
        var mode = doc.Style.Elements.Branch;
        if (mode == "none") return;
        var pen = new Pen(Palette("branch", "#6994B1"), 1.5);
        double y = (((doc.Frame ?? doc.Frameless)?.Layout == "layered" ? Frame.Bottom : mainRow.Bottom) + secondRow.Top) / 2;
        double x = mainRow.Width * .22, end = secondRow.X + secondRow.Width * .58;
        var path = new StreamGeometry();
        using (var stream = path.Open())
        {
            stream.BeginFigure(new Point(x, mainRow.Bottom - EdgeSize), false, false);
            double r = mode == "rounded" ? 5 : 0;
            stream.LineTo(new(x, y - r), true, false);
            stream.QuadraticBezierTo(new(x, y), new(x + r, y), true, false);
            stream.LineTo(new(end - r, y), true, false);
            stream.QuadraticBezierTo(new(end, y), new(end, y + r), true, false);
            stream.LineTo(new(end, secondRow.Top + EdgeSize), true, false);
        }
        dc.DrawGeometry(null, pen, path);
    }

    private void DrawRow(DrawingContext dc, Rect row, string left, string right, bool primary)
    {
        double inset = Math.Min(256, doc.Style.Edge);
        row.Inflate(-inset, -inset);
        double split = row.Width * (scene == 2 && primary ? 0.6 : 0.5);
        double space = primary && WithInput ? Math.Min(doc.Style.ColumnGap, split * .6) : 0;
        if (primary) dc.DrawRoundedRectangle(Palette("focus", "#FFCE54"), null,
            new Rect(row.X, row.Y, split - space / 2, row.Height), doc.Style.ChipRadius, doc.Style.ChipRadius);
        if (space > 0)
        {
            double mid = row.X + split, y = Center(row).Y;
            var ink = Palette("connector", doc.Style.Colors.GetValueOrDefault("branch", "#6994B1"));
            var mode = doc.Style.Elements.Connector;
            if (mode == "dot") dc.DrawEllipse(ink, null, new(mid, y), 2, 2);
            else if (mode != "none") dc.DrawLine(new Pen(ink, mode == "bar" ? 3 : 1),
                new(mid - space / 2, y), new(mid + space / 2, y));
        }
        void Label(string value, double x, double width, Brush color)
        {
            var text = Text(value, fontSize, color);
            text.SetFontFamily(chinese);
            for (int i = 0; i < value.Length;)
            {
                static bool Latin(char c) => char.IsAsciiLetterOrDigit(c) || c is >= '\u00c0' and <= '\u024f'
                    or >= '\u0300' and <= '\u036f' or >= '\u1e00' and <= '\u1eff';
                if (!Latin(value[i])) { ++i; continue; }
                int start = i++;
                while (i < value.Length && Latin(value[i])) ++i;
                bool label = start == 0 && char.IsDigit(value[start]);
                bool input = primary && scene == 0 && value == left;
                text.SetFontFamily(input ? InputFamily : label ? mono : english, start, i - start);
                if (label) text.SetFontSize(Math.Round(fontSize * 0.68), start, i - start);
            }
            double ratio = Math.Min(1, width / (text.Width + 2));
            dc.PushTransform(new TranslateTransform(x + width / 2, Center(row).Y));
            dc.PushTransform(new ScaleTransform(ratio, ratio));
            dc.DrawText(text, new(-text.Width / 2, -text.Height / 2));
            dc.Pop(); dc.Pop();
        }
        var normal = Palette("text", "#F2FAFF");
        Label(left, row.Left, split - space / 2, primary ? Palette("focus_text", "#15263D") : normal);
        Label(right, row.Left + split + space / 2, row.Width - split - space / 2, normal);
    }

    private void DrawLayers(DrawingContext dc, string plane)
    {
        for (int i = 0; i < layers.Length; i++)
        {
            var layer = doc.Layers[i];
            if (layer.Plane != plane || !VisibleLayer(layer)) continue;
            var image = originals[layer.Asset].Bitmap;
            double w = image.PixelWidth * layer.Scale, h = image.PixelHeight * layer.Scale;
            dc.PushOpacity(layer.Opacity);
            for (int j = 0; j < Copies(i); ++j)
            {
                var middle = Center(Instance(i, j));
                dc.PushTransform(new MatrixTransform(ImageTransform(i, middle)));
                if (layer.Mirrored) dc.PushTransform(new ScaleTransform(-1, 1, middle.X, middle.Y));
                dc.DrawImage(image, new Rect(middle.X - w / 2, middle.Y - h / 2, w, h));
                if (layer.Mirrored) dc.Pop();
                dc.Pop();
            }
            dc.Pop();
        }
    }

    // The renderer's layout bounds include the empty corners after rotation.
    // Edit in the bitmap's own axes, with handle spacing in screen units.
    private Rect ImageBox(int index)
    {
        var layer = doc.Layers[index];
        var image = originals[layer.Asset].Bitmap;
        var c = Screen(Center(layers[index]));
        double w = image.PixelWidth * layer.Scale * zoom, h = image.PixelHeight * layer.Scale * zoom;
        return new Rect(c.X - w / 2, c.Y - h / 2, w, h);
    }

    private Matrix Rotation(int index) => ImageTransform(index, Screen(Center(layers[index])));

    private Matrix ImageTransform(int index, Point center)
    {
        var matrix = Matrix.Identity;
        matrix.RotateAt(doc.Layers[index].Angle % 360, center.X, center.Y);
        if (doc.Layers[index].Align == "stretch")
        {
            // The client stretches the baked, already rotated bitmap.
            var l = doc.Layers[index];
            var image = originals[l.Asset].Bitmap;
            double width = Native.LayerPlan(0, 0, 1, 1, image.PixelWidth, image.PixelHeight,
                l.Angle, l.Scale, 0, 0, 0, 0)[2];
            matrix.ScaleAt(Frame.Width / width, 1, center.X, center.Y);
        }
        return matrix;
    }

    private bool Contains(int index, Point cursor)
    {
        var inverse = Rotation(index);
        inverse.Invert();
        var box = ImageBox(index);
        for (int j = 0; j < Copies(index); ++j)
            if (box.Contains(inverse.Transform(cursor - new Vector(j * placements[index].Step * zoom, 0))))
                return true;
        return false;
    }

    internal Point Handle(Tool tool)
    {
        if (selected < 0)
        {
            var frame = Screen(Frame);
            return new(Center(frame).X, tool == Tool.Top ? frame.Top - 7 : frame.Bottom + 7);
        }
        var box = ImageBox(selected);
        var matrix = Rotation(selected);
        Point top = matrix.Transform(new Point(Center(box).X, box.Top));
        Vector up = matrix.Transform(new Vector(0, -1));
        up.Normalize();
        if (tool == Tool.Mirror) return top + up * 30;
        if (tool == Tool.Rotate)
        {
            Vector right = new(-up.Y, up.X);
            return top + up * 30 + right * Math.Max(32, (matrix.Transform(box.TopRight) - top) * right + 10);
        }
        return matrix.Transform(box.BottomRight + new Vector(11, 11));
    }

    private void DrawHandles(DrawingContext dc)
    {
        if (selected < -1 || (selected < 0 && doc.Frame == null)) return;
        bool frame = selected < 0;
        var pen = new Pen(frame ? Teal : Violet, 1.5) { DashStyle = DashStyles.Dash };
        var box = frame ? Screen(Frame) : ImageBox(selected);
        box.Inflate(3, 3);
        if (!frame) dc.PushTransform(new MatrixTransform(Rotation(selected)));
        dc.DrawRectangle(null, pen, box);
        if (!frame)
        {
            var c = Center(box);
            dc.DrawLine(new Pen(Violet, 1.5), new(c.X, box.Top), new(c.X, box.Top - 18));
            if (gesture?.Tool == Tool.Rotate)
                dc.DrawEllipse(Violet, new Pen(Brushes.White, 1.5), c, 3.5, 3.5);
            dc.Pop();
        }
        foreach (var tool in frame ? new[] { Tool.Top, Tool.Bottom } : new[] { Tool.Mirror, Tool.Rotate, Tool.Scale })
        {
            var point = Handle(tool);
            if (frame) dc.DrawRoundedRectangle(Teal, new Pen(Brushes.White, 1.5),
                new Rect(point.X - 18, point.Y - 4, 36, 8), 4, 4);
            else
            {
                dc.DrawEllipse(Violet, new Pen(Brushes.White, 1.5), point, 12, 12);
                var glyph = Text(tool == Tool.Rotate ? "↻" : tool == Tool.Mirror ? "↔" : "↘", 16, Brushes.White);
                if (tool == Tool.Scale) dc.PushTransform(new RotateTransform(doc.Layers[selected].Angle % 360, point.X, point.Y));
                dc.DrawText(glyph, point - new Vector(glyph.Width / 2, glyph.Height / 2));
                if (tool == Tool.Scale) dc.Pop();
            }
        }
    }

    private bool Clipped(Point cursor) =>
        clipRight && cursor.X > Screen(new Point(Math.Max(content.Right, Frame.Right + 5), 0)).X;

    private (Tool Tool, int Index) Hit(Point cursor)
    {
        if (selected >= 0)
        {
            foreach (var tool in new[] { Tool.Mirror, Tool.Rotate, Tool.Scale })
                if ((cursor - Handle(tool)).Length <= 13) return (tool, selected);
        }
        else if (selected == -1 && doc.Frame != null)
        {
            foreach (var tool in new[] { Tool.Top, Tool.Bottom })
            {
                var d = cursor - Handle(tool);
                if (Math.Abs(d.X) <= 22 && Math.Abs(d.Y) <= 9) return (tool, -1);
            }
        }
        if (Clipped(cursor)) return (Tool.None, -2);
        if (selected >= 0 && Contains(selected, cursor)) return (Tool.Move, selected);
        foreach (var plane in new[] { "foreground", "background" })
            for (int i = layers.Length - 1; i >= 0; i--)
                if (doc.Layers[i].Plane == plane && VisibleLayer(doc.Layers[i]) && Contains(i, cursor))
                    return (Tool.Move, i);
        return (Tool.None, doc.Frame != null && Screen(Frame).Contains(cursor) ? -1 : -2);
    }

    internal bool Begin(Point mouse, bool twice = false)
    {
        var (tool, index) = Hit(mouse);
        if (index != selected) { selected = index; SelectionChanged?.Invoke(index); InvalidateVisual(); }
        if (tool == Tool.None) return false;
        if (twice && index == -1)
        {
            if (doc.Frame!.Height != 0) Edited?.Invoke(doc with { Frame = doc.Frame with { Height = 0 } });
            return false;
        }
        if (tool == Tool.Mirror)
        {
            Edited?.Invoke(Artwork.Flip(doc, index));
            return false;
        }
        gesture = new(doc, index, tool, mouse, index < 0 ? Frame : layers[index], zoom);
        if (tool == Tool.Rotate) InvalidateVisual();
        return true;
    }

    internal void Update(Point mouse)
    {
        if (gesture is not { } g) return;
        Vector delta = (mouse - g.Mouse) / g.Zoom;
        if (delta.LengthSquared == 0) { Layout(g.Start); return; }
        if (g.Index < 0)
        {
            double change = (g.Tool == Tool.Top ? -2 : 2) * delta.Y;
            int height = (int)Math.Clamp(Math.Round(g.Bounds.Height + change), 1, 2048);
            Layout(g.Start with { Frame = g.Start.Frame! with { Height = height } });
            Info?.Invoke($"实际高度  {Frame.Height:0}    ·    双击拖柄恢复自动");
            return;
        }
        var layer = g.Start.Layers[g.Index];
        if (g.Tool != Tool.Move)
        {
            Point center = Screen(Center(g.Bounds));
            Vector a = g.Mouse - center, b = mouse - center;
            if (b.Length < 1 || a.Length < 1) return;
            layer = g.Tool == Tool.Rotate
                ? layer with { Angle = (layer.Angle % 360 + Vector.AngleBetween(a, b) + 360) % 360 }
                : layer with { Scale = Math.Clamp(layer.Scale * b.Length / a.Length, 0.01, 8192) };
            var changed = Place(layer, Frame, originals[layer.Asset].Bitmap).First;
            delta = Center(g.Bounds) - Center(changed);
        }
        layer = layer with { X = Math.Clamp(layer.X + delta.X, -65536, 65536), Y = Math.Clamp(layer.Y + delta.Y, -65536, 65536) };
        Layout(Artwork.Replace(g.Start, g.Index, layer));
        Info?.Invoke(g.Tool switch
        {
            Tool.Rotate => $"旋转  {layer.Angle:0.#}°",
            Tool.Scale => $"缩放  {layer.Scale:P0}",
            _ => $"X  {layer.X:0.#}    Y  {layer.Y:0.#}"
        });
    }

    internal void Finish(bool cancel)
    {
        if (gesture is not { } g) return;
        gesture = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (cancel) Layout(g.Start);
        else Edited?.Invoke(doc);
        InvalidateVisual();
        Info?.Invoke("");
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        var point = e.GetPosition(this);
        if (!SelectPreviewWord(point) && Begin(point, e.ClickCount == 2) && !CaptureMouse()) Finish(true);
        e.Handled = true;
    }

    // Editing uses the logical regions, independent of glyph ink and image IDs.
    // Several slots may share one PNG. Only fall back to the generic slot when
    // it actually supplies the image for this particular chip.
    private string? PartAt(Point point)
    {
        if (display is not { V2: true } view || zoom <= 0 || Clipped(point)) return null;
        bool Inside(double[] rect) => rect[2] > 0 && rect[3] > 0 && Screen(Display.Bounds(rect)).Contains(point);
        // In input_box mode the input region also contains the main chips.
        foreach (var chip in view.Chips)
        {
            if (!Inside(chip.Rect)) continue;
            string key = chip.Tone switch // NovaUIChipTone
            {
                1 => "chip_purple_skin", 2 => "chip_orange_skin",
                3 => "chip_green_skin", 4 => "chip_focus_skin", _ => "chip_blue_skin"
            };
            return !doc.Components.ContainsKey(key) && doc.Components.ContainsKey("chip_skin") ? "chip_skin" : key;
        }
        if (view.CandidateList is { } list ? Inside(list) : view.Chips.Length == 0 && Inside(view.Candidates))
            return "candidates_skin";
        return Inside(view.Input) ? "preedit_skin" : null;
    }

    internal bool PickPart(Point point)
    {
        if (Dragging || zoom <= 0 || Clipped(point)) return false;
        if (ComponentPicked != null && PartAt(point) is { } key) ComponentPicked.Invoke(key);
        else
        {
            var (_, index) = Hit(point);
            if (index < -1 || SelectionChanged == null) return false;
            SelectionChanged.Invoke(index);
        }
        return true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        if (Dragging || (ComponentPicked == null && SelectionChanged == null)) return;
        Focus();
        e.Handled = PickPart(e.GetPosition(this));
    }

    private static readonly Dictionary<string, string> PartTips =
        ComponentArt.Slots.ToDictionary(slot => slot.Key, slot => $"右键编辑{slot.Label}贴图");

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point p = e.GetPosition(this);
        if (Dragging) { Update(p); return; }
        var (hit, index) = Hit(p);
        ToolTip = hit == Tool.Mirror ? "水平镜像" :
            ComponentPicked != null && PartAt(p) is { } key ? PartTips[key] :
            index == -1 && SelectionChanged != null ? "右键编辑主框" : null;
        Cursor = hit switch
        {
            Tool.Move => Cursors.SizeAll, Tool.Rotate or Tool.Mirror => Cursors.Hand,
            Tool.Scale => ((int)Math.Round((doc.Layers[selected].Angle % 360) / 45) & 3) switch
            {
                0 => Cursors.SizeNWSE, 1 => Cursors.SizeNS, 2 => Cursors.SizeNESW, _ => Cursors.SizeWE
            },
            Tool.Top or Tool.Bottom => Cursors.SizeNS, _ => Cursors.Arrow
        };
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => Finish(false);
    protected override void OnLostMouseCapture(MouseEventArgs e) => Finish(true);
}
