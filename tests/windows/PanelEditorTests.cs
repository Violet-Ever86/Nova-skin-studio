using NovaStudio;
using System.IO;
using System.Windows;
using System.Windows.Controls;

internal static partial class Program
{
    private static void TestPanelEditor(string dir, string? shots = null)
    {
        if (shots == null) CanvasEditingTests.Run(dir);
        if (shots != null) Directory.CreateDirectory(shots);
        foreach (var (key, title) in Editor.PanelSamples)
        {
            var doc = Editor.LoadPanelSample(key);
            Native.Validate(doc);
            var expected = key switch { "rail" => "segmented", "memo" => "input_box", "night" => "classic", _ => "horizontal" };
            Check(doc.Style.Panel.Mode == expected && doc.Title == title && doc.UsesSkinV2 &&
                doc.Components.Count > 0 && doc.Origin == null && doc.Readme == null, $"template {key}");
            Check(Editor.LoadPanelSample(key).Id != doc.Id, "new sample has an independent ID");
            var editor = new Editor(doc);
            Render(editor.Surface, 1194, 717);
            Check(editor.Scenes.Children.Count == 12 &&
                ((Button)editor.Scenes.Children[11]).Content.Equals("单字选中") && editor.ScenarioLabel.Text.Contains(
                Editor.PanelModes.Single(m => m.Key == expected).Name), "layout label");
            var path = Path.Combine(dir, $"{key}.novaplugin");
            editor.Work.Save(path);
            Check(!editor.Work.Pending, "saved panel " + key);
            foreach (var parsed in new[] { Native.Open(path), ThemeProject.Open(path) })
            {
                Check(parsed.Style.Panel == doc.Style.Panel && parsed.UsesSkinV2, "layout round trip " + key);
                Check(parsed.Components.Count == doc.Components.Count, "components round trip");
                foreach (var (id, part) in doc.Components)
                {
                    var other = parsed.Components[id];
                    Check(part.Asset == other.Asset && part.Slice.SequenceEqual(other.Slice) &&
                        part.Padding.SequenceEqual(other.Padding) && part.Opacity == other.Opacity &&
                        parsed.Assets[part.Asset].SequenceEqual(doc.Assets[part.Asset]), id + " source and insets");
                }
            }
            if (shots != null)
            {
                Native.Export(doc with { Id = "studio-" + key }, Path.Combine(shots, "studio-" + key + ".novaplugin"), true, true);
                Render(editor.Surface, 1280, 800, Path.Combine(shots, key + ".png"));
            }
            editor.PartsButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(editor.Surface, 1280, 800, shots == null ? null : Path.Combine(shots, key + "-parts.png"));
            Check(editor.Properties.Children.OfType<SliceView>().Count() == 1, "PNG slice grips");
            if (key == "rail")
            {
                Render(editor.Surface, 924, 532, shots == null ? null : Path.Combine(shots, "compact.png"));
                Check(((FrameworkElement)editor.LayerItems.Parent).ActualHeight >= 46, "layer controls at minimum height");
            }
            editor.PanelButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            string mode = expected == "segmented" ? "input_box" : "segmented";
            editor.SetPanelMode(mode);
            Check(editor.Work.Current.Style.Panel.Mode == mode, "switch panel layout");
            editor.Work.Undo();
            Check(editor.Work.Current.Style.Panel.Mode == expected, "undo layout");
            editor.Work.Redo();
            Check(editor.Work.Current.Style.Panel.Mode == mode, "redo layout");
            editor.Work.MarkUnchanged();
            editor.Close();
        }

        var sample = Editor.LoadPanelSample("rail");
        var png = sample.Assets[sample.Components.First().Value.Asset];
        var blank = Artwork.Blank();
        Reject(() => ComponentArt.Put(blank, "not_a_slot", png));
        Reject(() => ComponentArt.Put(blank, "chip_skin", [0, 1, 2]));
        var one = ComponentArt.Put(blank, "chip_skin", png);
        var two = ComponentArt.Put(one, "chip_focus_skin", png);
        Check(one.Assets.Count == 1 && two.Assets.Count == 1 && blank.Assets.Count == 0, "shared PNG leaves history intact");
        var first = ComponentArt.Remove(two, "chip_skin");
        Check(first.Assets.Count == 1 && first.Frame == null && first.Components.Count == 1, "reused image survives deletion");
        var file = Path.Combine(dir, "no-frame.novaplugin");
        var insets = new FrameData { Padding = [10, 2, 8, 4], MinWidth = 170, Height = 42, Layout = "layered" };
        new Session(first with { Frameless = insets }).Save(file);
        var reopened = Native.Open(file);
        Check(reopened.Frame == null && reopened.Components.Count == 1 && reopened.UsesV2, "component without frame");
        var saved = ThemeProject.Open(file);
        Check(saved.Local.StaticId == reopened.Origin!.Id && saved.Local.BaseId == null, "component-only variant ID");
        Check(reopened.Frameless?.Padding.SequenceEqual(insets.Padding) == true &&
            reopened.Frameless.Layout == "layered" && reopened.Frameless.MinWidth == 170 && reopened.Frameless.Height == 42,
            "preserve geometry without a frame");
        var clean = ComponentArt.Remove(reopened, "chip_focus_skin");
        Check(!clean.HasImages && clean.Assets.Count == 0 && !clean.UsesSkinV2, "remove last component");
        Reject(() => Native.Validate(one with { Style = one.Style with { Panel = new PanelOptions(ItemGap: 25) } }));
        if (Native.EffectsAvailable && Native.FocusAvailable)
        {
            var gif = Convert.FromHexString("47494638396102000100810000" + "000000ff000000ff00ffffff" +
                "21f90404050000002c00000000010001000002024c0100" +
                "21f90404060000002c01000000010001000002025401003b");
            string gifFile = Path.Combine(dir, "slot.gif"), pngFile = Path.Combine(dir, "slot.png");
            File.WriteAllBytes(gifFile, gif);
            File.WriteAllBytes(pngFile, png);
            var mixed = sample with { Motion = SkinEffect.Import(gifFile), FocusDecoration = SkinEffect.Import(pngFile, true) };
            var pack = Path.Combine(dir, "combined-panel.novaplugin");
            new Session(mixed).Save(pack);
            var result = Native.Open(pack);
            Check(result.Components.Count == sample.Components.Count && result.Motion?.Hash == mixed.Motion.Hash &&
                result.FocusDecoration?.Hash == mixed.FocusDecoration.Hash, "static v2 + motion + focus");
        }
    }
}
