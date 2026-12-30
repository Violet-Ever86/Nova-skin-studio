using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NovaStudio;

internal sealed class SliceView : FrameworkElement
{
    private readonly BitmapSource image;
    private readonly Action<int[]> commit;
    private readonly Brush checker = ColorPanel.Checker();
    private readonly Pen guide = new(Brushes.Teal, 1.5) { DashStyle = DashStyles.Dash };
    private readonly Pen outline = new(Brushes.White, 2.5);
    private int[] slice;
    private int drag = -1;
    private int original;
    private Rect area;

    internal SliceView(BitmapSource image, ComponentData part, Action<int[]> commit)
    {
        this.image = image;
        this.commit = commit;
        slice = [..part.Slice];
        Height = 136;
        Margin = new Thickness(0, 3, 0, 6);
        Focusable = true;
        ToolTip = "拖动虚线调整九宫格。按 Esc 取消拖动。";
    }

    internal void UpdateData(ComponentData? part)
    {
        if (part == null || drag >= 0) return;
        slice = [..part.Slice];
        InvalidateVisual();
    }
    private double Guide(int edge) => edge switch
    {
        0 => area.Left + area.Width * slice[0] / image.PixelWidth,
        1 => area.Top + area.Height * slice[1] / image.PixelHeight,
        2 => area.Right - area.Width * slice[2] / image.PixelWidth,
        _ => area.Bottom - area.Height * slice[3] / image.PixelHeight
    };

    protected override void OnRender(DrawingContext dc)
    {
        double scale = Math.Min((ActualWidth - 24) / image.PixelWidth, (ActualHeight - 24) / image.PixelHeight);
        area = Rect.Empty;
        if (scale <= 0) return;
        double w = image.PixelWidth * scale, h = image.PixelHeight * scale;
        area = new Rect((ActualWidth - w) / 2, (ActualHeight - h) / 2, w, h);
        dc.DrawRoundedRectangle(checker, null, new Rect(RenderSize), 6, 6);
        dc.DrawImage(image, area);
        for (int i = 0; i < 4; i++)
        {
            double d = Guide(i);
            bool x = i % 2 == 0;
            Point p = x ? new(d, area.Top - 6) : new(area.Left - 6, d);
            Point q = x ? new(d, area.Bottom + 6) : new(area.Right + 6, d);
            dc.DrawLine(outline, p, q);
            dc.DrawLine(guide, p, q);
            dc.DrawEllipse(drag == i ? Brushes.DarkOrange : Brushes.Teal, outline, i < 2 ? p : q, 4, 4);
        }
    }
    private int Hit(Point pt)
    {
        if (area.IsEmpty) return -1;
        int best = -1;
        double min = 7;
        for (int i = 0; i < 4; i++)
        {
            bool x = i % 2 == 0;
            double pos = x ? pt.Y : pt.X;
            double start = x ? area.Top : area.Left, end = x ? area.Bottom : area.Right;
            if (pos < start - 11 || pos > end + 11) continue;
            double distance = Math.Abs((x ? pt.X : pt.Y) - Guide(i));
            if (distance < 6 && (i < 2 ? pos < start : pos > end)) return i;
            if (distance < min) { min = distance; best = i; }
        }
        return best;
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        int edge = Hit(e.GetPosition(this));
        if (edge < 0 || !CaptureMouse()) return;
        drag = edge;
        original = slice[edge];
        e.Handled = true;
        InvalidateVisual();
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        var pt = e.GetPosition(this);
        int edge = drag < 0 ? Hit(pt) : drag;
        Cursor = edge < 0 ? Cursors.Arrow : edge % 2 == 0 ? Cursors.SizeWE : Cursors.SizeNS;
        if (drag < 0 || area.IsEmpty) return;
        bool x = drag % 2 == 0;
        int size = x ? image.PixelWidth : image.PixelHeight;
        double t = x ? (pt.X - area.Left) / area.Width : (pt.Y - area.Top) / area.Height;
        slice[drag] = Math.Clamp((int)Math.Round((drag < 2 ? t : 1 - t) * size), 0, size - slice[drag ^ 2] - 1);
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (drag < 0) return;
        bool changed = slice[drag] != original;
        drag = -1;
        ReleaseMouseCapture();
        InvalidateVisual();
        e.Handled = true;
        if (changed) commit([..slice]);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && drag >= 0) { ReleaseMouseCapture(); e.Handled = true; }
    }
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        if (drag >= 0) slice[drag] = original;
        drag = -1;
        InvalidateVisual();
    }
}
