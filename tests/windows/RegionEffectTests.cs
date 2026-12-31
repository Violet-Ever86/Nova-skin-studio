using NovaStudio;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;

internal static partial class Program
{
    private static void TestRegionEffects(string root)
    {
        foreach (var (id, title) in Editor.RegionSamples)
        {
            var sample = Editor.LoadPanelSample(id);
            var copy = Editor.LoadPanelSample(id);
            Check(sample.Id != copy.Id && sample.Origin == null && sample.Title == title && sample.HasEffects,
                "embedded regional example opens independently");
            var panel = new Editor(sample);
            Render(panel.Surface, 940, 570);
            Check(panel.SamplesButton.ContextMenu!.Items.OfType<MenuItem>().Any(m => m.Tag as string == id),
                "embedded regional example is discoverable");
            Check(!panel.CanvasView.PredictionCrossesFrame && !panel.CanvasView.ForegroundCoversText(),
                "split frame does not cross candidates");
            panel.Close();
        }
        var doc = Editor.LoadPanelSample("rail");
        var art = doc.Assets[doc.Components["chip_focus_skin"].Asset];
        SkinEffect Fx(string anchor, string target, bool focus = false) =>
            new([..Encoding.ASCII.GetBytes($"NOVAFX 1\nanchor={anchor}\ntarget={target}\ncolumns=1\ndurations=90\n\n"),
                 ..art], focus);
        Reject(() => Fx("background", "current"));
        Reject(() => Fx("stamp", "candidate_list", true));
        Reject(() => Fx("background", "missing"));
        Reject(() => Fx("background", "main_row\ntarget=main_row"));
        var main = Fx("background", "main_row");
        var list = Fx("background", "candidate_list");
        var current = Fx("glide", "current", true);
        var view = new Preview { Playing = false };
        Check(main.Target == EffectTarget.MainRow && list.Target == EffectTarget.CandidateList &&
              current.Target == EffectTarget.Current, "targets come from the native parser");
        var both = doc with { Motion = list, FocusDecoration = current };
        foreach (var mode in Editor.PanelModes)
        foreach (var scene in new[] { 9, 12, 6 })
        {
            var model = both with { Style = both.Style with { Panel = both.Style.Panel with { Mode = mode.Key } } };
            view.Set(model, -2, scene, false);
            Render(view, 880, 520);
            var display = view.Official!;
            Check(view.MotionBounds == Display.Bounds(display.CandidateList!), "list region " + mode.Key);
            var rows = display.Hits.Where(h => h.IsAlternative).OrderBy(h => h.Value).ToArray();
            Check(rows.Length == 4 && view.DecorationBox!.SequenceEqual(rows[0].Rect), "current is first");
            var second = Display.Bounds(rows[1].Rect);
            Check(view.SelectPreviewWord(view.Screen(second.TopLeft + new Vector(second.Width/2,second.Height/2))) &&
                view.DecorationBox!.SequenceEqual(rows[1].Rect), "current follows PIN hit " + mode.Key);
            view.CycleCandidate();
            Check(view.CyclesAlternatives && view.DecorationBox!.SequenceEqual(rows[2].Rect),
                "cycling follows the decorated alternative");
            view.Set(model with { Motion = main }, -2, scene, false);
            Render(view, 880, 520);
            Check(view.MotionBounds == view.MainRegion, "input region " + mode.Key);
        }
        view.Set(both, -2, 13, false);
        Check(view.DecorationBox == null && view.MotionBounds == null, "collapse hides list and current");
        var collapsed = Pixels(Render(view, 660, 420));
        view.Set(doc, -2, 13, false);
        Check(Pixels(Render(view, 660, 420)).SequenceEqual(collapsed), "hidden attachments leave no pixels");
        view.Set(both, -2, 7, false);
        Check(view.DecorationBox == null, "prediction without current has no decoration");
        view.Set(both, -2, 4, false);
        Check(view.DecorationBox!.SequenceEqual(view.Official!.Hits.Single(h => h.Action == 0 && h.Value == 0).Rect),
            "normal candidate list uses selected row");
        view.Set(doc, -2, 9, false);
        var still = Pixels(Render(view, 860, 500));
        view.Set(doc with { Motion = list }, -2, 9, false);
        Check(!still.SequenceEqual(Pixels(Render(view, 860, 500))), "list visible over candidate PNG");
        var path = Path.Combine(root, "attached.novaplugin");
        var session = new Session(both);
        session.Save(path);
        foreach (var reopened in new[] { Native.Open(path), ThemeProject.Open(path) })
            Check(reopened.Motion?.Hash == list.Hash && reopened.FocusDecoration?.Hash == current.Hash &&
                reopened.FocusDecoration.Target == EffectTarget.Current, "region targets persist");
    }

    private static void ExportRegionExamples(string effects, string demo, string output)
    {
        Directory.CreateDirectory(output);
        var source = Native.Open(demo);
        SkinEffect Fx(string name, bool focus = false) => SkinEffect.Import(Path.Combine(effects,name+".novafx"), focus);
        foreach (bool list in new[] { false, true })
        {
            string tag = list ? "tide" : "aurora";
            var doc = source with
            {
                Id = "studio-region-" + tag, Revision = 1, Title = list ? "观星号 · 潮汐备选" : "观星号 · 极光主行",
                Origin = null, Readme = null,
                // Keep the image edge inside the five-pixel gap above/below
                // alternatives, including when the panel opens upwards.
                Style = source.Style with { Edge = 4 },
                Frame = source.Frame! with { Layout = "layered", Height = 0, Padding = [9,0,78,0] },
                Layers = [source.Layers[0],source.Layers[2] with
                    { Align = "center", Scale = source.Layers[2].Scale * .74, X = -6, Y = 0 }],
                Components = new(source.Components)
                {
                    ["preedit_skin"] = source.Components["preedit_skin"] with { Padding = [4,0,4,1] },
                    ["candidates_skin"] = source.Components["candidates_skin"] with { Padding = [2,0,2,0] }
                },
                Motion = Fx(list ? "tide-list" : "aurora-row"),
                FocusDecoration = Fx(list ? "comet-current" : "butterfly", true)
            };
            var path = Path.Combine(output, "studio-" + tag + ".novaplugin");
            Native.Export(doc.Pruned(), path, true, true);
            var copy = Native.Open(path);
            Check(copy.Components.Count == 8 && copy.Motion?.Hash == doc.Motion.Hash &&
                  copy.FocusDecoration?.Hash == doc.FocusDecoration.Hash, "reopen regional example");
            var editor = new Editor(copy);
            editor.CanvasView.Playing = false;
            editor.PlayEffect.Content = "播放";
            Render(editor.Surface, 1260, 800, Path.Combine(output, tag + ".png"));
            var view = editor.CanvasView;
            var second = Display.Bounds(view.Official!.Hits.Single(h => h.IsAlternative && h.Value == 2).Rect);
            Check(view.SelectPreviewWord(view.Screen(second.TopLeft + new Vector(second.Width/2,second.Height/2))), "switch item");
            Render(editor.Surface, 1260, 800, Path.Combine(output, tag + "-second.png"));
            editor.Close();
            var review = new PreviewReview(copy);
            Check(review.Samples.All(v => !v.ForegroundCoversText() && !v.PredictionCrossesFrame),
                "review all six regions before packaging");
            Render(review.Surface, 1150, 816, Path.Combine(output, tag + "-review.png"));
            review.Close();
        }
    }
}
