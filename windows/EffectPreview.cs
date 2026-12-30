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
        int scene = doc.Style.Panel.Mode == "input_box" ? 10 : doc.UsesV2 ? 9 : 1;
        view.Set(doc, -2, scene, false);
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
    private int previewCandidate = -1, previewAlternative;
    private bool Upward => display?.Upward ?? scene == 3;
    private static bool Enhanced(Document model) => model.UsesV2 || model.HasEffects;
    private bool InteractivePanel => Enhanced(doc) || scene >= 9;
    private void ResetFocusPlayer()
    {
        focusPlayer?.Dispose();
        focusPlayer = null;
    }

    internal Rect? MotionBounds => doc.Motion?.Target switch
    {
        EffectTarget.MainRow => display == null ? null : mainRow,
        EffectTarget.CandidateList => display?.CandidateList is { } list ? Display.Bounds(list) : null,
        _ => content
    };

    internal double[]? DecorationBox => doc.FocusDecoration?.Target == EffectTarget.Current
        ? display?.CurrentItem : display?.Focus;

    private void DrawMotion(DrawingContext dc)
    {
        if (doc.Motion is { } fx && MotionBounds is { Width: > 0, Height: > 0 } bounds)
            DrawEffect(dc, fx, fx.Sample(bounds, clock, quiet, Upward), bounds);
    }

    private void DrawFocus(DrawingContext dc)
    {
        if (doc.FocusDecoration is not { } fx || DecorationBox is not { } box)
        {
            ResetFocusPlayer();
            return;
        }
        // Each view, including the poster, owns a separate transition state.
        focusPlayer ??= Native.OpenEffect(fx.Data).Item1;
        var frame = Native.SampleFocus(focusPlayer, content, Display.Bounds(box), clock, !Playing && clock == 0);
        DrawEffect(dc, fx, frame, content);
    }

    private IEnumerable<Display.Hit> Words => display?.Hits.Where(h => h.Action is 0 or 2) ?? [];
    internal bool CyclesAlternatives => doc.FocusDecoration?.Target == EffectTarget.Current &&
        display?.CurrentItem != null && display.Hits.Count(h => h.IsAlternative) > 1;
    internal bool CanCycle => InteractivePanel && (CyclesAlternatives || display?.Focus != null && Words.Skip(1).Any());

    private void ChoosePreviewWord(int index, int alternative = 0)
    {
        previewCandidate = index;
        previewAlternative = alternative;
        if (!Playing) ResetFocusPlayer();
        WakeMotion();
        Layout(doc);
    }

    internal void CycleCandidate()
    {
        if (!CanCycle) return;
        if (CyclesAlternatives)
        {
            var rows = display!.Hits.Where(h => h.IsAlternative).OrderBy(h => h.Value).ToArray();
            int selected = Array.FindIndex(rows, h => h.Rect.AsSpan().SequenceEqual(display.CurrentItem));
            ChoosePreviewWord(previewCandidate, rows[(selected + 1) % rows.Length].Value);
            return;
        }
        var hits = Words.ToArray();
        int current = Array.FindIndex(hits, h => h.Value == Math.Max(0, previewCandidate));
        ChoosePreviewWord(hits[(current + 1) % hits.Length].Value);
    }

    internal bool SelectPreviewWord(Point point)
    {
        if (!CanCycle || Hit(point).Tool != Tool.None) return false;
        if (InteractivePanel && display!.Hits.FirstOrDefault(h => h.IsAlternative &&
                Screen(Display.Bounds(h.Rect)).Contains(point)) is { } choice)
        {
            ChoosePreviewWord(previewCandidate, choice.Value);
            return true;
        }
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

    private void DrawEffect(DrawingContext dc, SkinEffect fx, SkinEffect.Frame frame, Rect bounds)
    {
        var brush = new ImageBrush(fx.Atlas)
        {
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewbox = frame.SourceRect,
            Stretch = Stretch.Fill
        };
        brush.Freeze();
        // A band may end inside the panel. Its inner edge must stay straight.
        double radius = fx.Target == EffectTarget.CandidateList ? doc.Style.ChipRadius : doc.Style.CardRadius;
        if (fx.Anchor == 0) dc.PushClip(new RectangleGeometry(bounds, radius, radius));
        dc.DrawRectangle(brush, null, frame.Destination);
        if (fx.Anchor == 0) dc.Pop();
        if (frame.Next > 0 && (nextFrame == 0 || frame.Next < nextFrame)) nextFrame = frame.Next;
    }

    private void EndEffects()
    {
        if (!IsVisible || !IsLoaded || !Playing || nextFrame == 0) return;
        tick.Interval = TimeSpan.FromMilliseconds(Math.Max(34u, nextFrame));
        tick.Start();
    }
}
