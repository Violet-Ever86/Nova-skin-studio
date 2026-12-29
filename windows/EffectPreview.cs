using System.Diagnostics;
using System.IO;
using System.Windows.Media.Imaging;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace NovaStudio;

internal sealed partial class Preview
{
    // The packaged poster uses a detached view. No timer, handles or editor chrome.
    internal static byte[] Poster(Document doc)
    {
        var view = new Preview { Playing = false };
        view.Set(doc, -2, 1, false);
        var size = new Size(1080, 384);
        view.Measure(size);
        view.Arrange(new Rect(size));
        view.UpdateLayout();
        var bitmap = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var output = new MemoryStream();
        encoder.Save(output);
        return output.ToArray();
    }

    private readonly DispatcherTimer tick = new(DispatcherPriority.Background);
    private readonly Stopwatch timeline = new();
    private ulong clock, quiet, lastActivity;
    private uint nextFrame;

    private bool playing = SystemParameters.ClientAreaAnimation;
    internal bool Playing
    {
        get => playing;
        set
        {
            playing = value;
            if (playing && IsVisible) timeline.Start();
            else { timeline.Stop(); tick.Stop(); }
            InvalidateVisual();
        }
    }

    private Native.EffectHandle? focusPlayer;
    private int previewCandidate = -1;
    private void ResetFocusPlayer()
    {
        focusPlayer?.Dispose();
        focusPlayer = null;
    }

    private void DrawFocus(DrawingContext dc, Display view)
    {
        if (doc.FocusDecoration is not { } fx || view.Focus is not { } box)
        {
            ResetFocusPlayer();
            return;
        }
        // Each view, including the poster, owns a separate transition state.
        focusPlayer ??= Native.OpenEffect(fx.Data).Item1;
        var frame = Native.SampleFocus(focusPlayer, content, Display.Bounds(box), clock, !Playing && clock == 0);
        DrawEffect(dc, fx, frame);
    }

    private IEnumerable<Display.Hit> Words => display?.Hits.Where(h => h.Action is 0 or 2) ?? [];
    internal bool CanCycle => doc.FocusDecoration != null && display?.Focus != null && Words.Skip(1).Any();

    private void ChoosePreviewWord(int index)
    {
        previewCandidate = index;
        if (!Playing) ResetFocusPlayer();
        WakeMotion();
        Layout(doc);
    }

    internal void CycleCandidate()
    {
        if (!CanCycle) return;
        var hits = Words.ToArray();
        int current = Array.FindIndex(hits, h => h.Value == Math.Max(0, previewCandidate));
        ChoosePreviewWord(hits[(current + 1) % hits.Length].Value);
    }

    private bool SelectPreviewWord(Point point)
    {
        if (!CanCycle || Hit(point).Tool != Tool.None) return false;
        var hit = Words.FirstOrDefault(h => Screen(Display.Bounds(h.Rect)).Contains(point));
        if (hit == null) return false;
        ChoosePreviewWord(hit.Value);
        return true;
    }

    private void InitPlayback()
    {
        tick.Tick += (_, _) => { tick.Stop(); InvalidateVisual(); };
        IsVisibleChanged += (_, _) => RestartPlayback();
        Unloaded += (_, _) => { tick.Stop(); timeline.Reset(); ResetFocusPlayer(); };
        PreviewMouseLeftButtonDown += (_, _) => WakeMotion();
    }

    private void RestartPlayback()
    {
        ResetFocusPlayer();
        tick.Stop();
        timeline.Reset();
        lastActivity = 0;
        if (IsVisible && Playing) { timeline.Start(); InvalidateVisual(); }
    }

    private void WakeMotion()
    {
        if (doc.Motion == null) return;
        lastActivity = (ulong)timeline.ElapsedMilliseconds;
        InvalidateVisual();
    }

    private void BeginEffects()
    {
        tick.Stop();
        nextFrame = 0;
        clock = (ulong)timeline.ElapsedMilliseconds;
        quiet = clock - Math.Min(clock, lastActivity);
    }

    private void DrawEffect(DrawingContext dc, SkinEffect fx, SkinEffect.Frame frame)
    {
        var src = frame.Source;
        var brush = new ImageBrush(fx.Atlas)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(src.X, src.Y, src.Width, src.Height),
            Stretch = Stretch.Fill
        };
        brush.Freeze();
        double radius = fx.Anchor == 0 ? doc.Style.CardRadius : 0;
        dc.DrawRoundedRectangle(brush, null, frame.Destination, radius, radius);
        if (frame.Next > 0 && (nextFrame == 0 || frame.Next < nextFrame)) nextFrame = frame.Next;
    }

    private void EndEffects()
    {
        if (!IsVisible || !IsLoaded || !Playing || nextFrame == 0) return;
        tick.Interval = TimeSpan.FromMilliseconds(Math.Max(34u, nextFrame));
        tick.Start();
    }
}
