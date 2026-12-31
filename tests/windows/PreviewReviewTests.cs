using NovaStudio;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

internal static partial class Program
{
    static byte[] Pixels(BitmapSource image)
    {
        var buffer = new byte[image.PixelWidth * image.PixelHeight * 4];
        image.CopyPixels(buffer, image.PixelWidth * 4, 0);
        return buffer;
    }

    static void TestReview()
    {
        var shots = Environment.GetEnvironmentVariable("STUDIO_REVIEW_SHOTS");
        string? Shot(string name) => string.IsNullOrEmpty(shots) ? null : Path.Combine(shots, name + ".png");
        if (!string.IsNullOrEmpty(shots)) Directory.CreateDirectory(shots);
        var doc = Editor.LoadPanelSample("rail");
        var dialog = new PreviewReview(doc);
        Render(dialog.Surface, 1150, 805, Shot("review"));
        var samples = dialog.Samples.ToArray();
        Check(samples.Length == 6 && samples.All(v => !v.Playing), "review uses six still samples");
        var down = samples[2].Official!;
        var up = samples[3].Official!;
        Check(!down.Upward && up.Upward && down.Chips.Length == 5 && up.Chips.Length == 5 &&
              up.Runs.Select(r => r.Text).Order().SequenceEqual(down.Runs.Select(r => r.Text).Order()),
              "review compares the same phrase in both directions");
        Check(samples[0].Official!.CandidateList == null && down.CandidateList != null,
            "short phrase is collapsed");
        dialog.WithArt.IsChecked = false;
        dialog.RefreshSamples();
        Check(samples.All(v => v.Official!.Patches.Length == 0) && !dialog.WithFront.IsEnabled,
            "theme-only review hides component art");
        dialog.WithArt.IsChecked = true;
        dialog.RefreshSamples();
        Check(samples[2].Official!.Patches.Length > 0 && doc.Components.Count != 0,
            "comparison preserves source artwork");
        dialog.Close();

        var view = new Preview { Playing = false };
        var plain = Artwork.Blank();
        var style = plain.Style;
        Document Mode(string selection) => plain with { Style = style with
            { Elements = style.Elements with { SelectedChar = selection } } };
        view.Set(Mode("invert"), -2, 11, false);
        Check(view.Official!.Runs.Any(r => r.Text == "周末" && r.Start == 0 && r.End == 1), "inverted first character");
        view.Set(Mode("underline"), -2, 11, false);
        Check(view.Official!.Boxes.Any(b => b.Rect[3] == 2) &&
            !view.Official.Runs.Any(r => r.Text == "周末" && r.End == 1), "underlined first character");
        var lowContrast = plain with { Style = style with
            { Colors = new() { ["text"] = "#252525", ["card"] = "#252525", ["alt_fill"] = "#252525" } } };
        view.Set(lowContrast, -2, 9, false);
        Check(!string.IsNullOrWhiteSpace(view.Official!.ThemeAdvice), "colour check reports identical foreground/background");

        var before = Pixels(Render(view, 780, 470));
        var hit = view.Official.Hits.First(h => h.IsAlternative && h.Value == 2);
        view.HoverAt(view.Screen(Display.Bounds(hit.Rect).TopLeft + new Vector(5,5)));
        Check(!before.SequenceEqual(Pixels(Render(view, 780, 470))), "hover uses ALT_HOVER");
        view.HoverAt(null);
        Check(before.SequenceEqual(Pixels(Render(view, 780, 470))), "hover clears without a document change");
        var id = doc.Components["chip_focus_skin"].Asset;
        var covered = doc with { Layers = [new LayerData
            { Asset = id, Plane = "foreground", Scale = 12, Side = "left", Align = "start" }] };
        view.Set(covered, -2, 9, false);
        Check(view.ForegroundCoversText(), "foreground drawn over text raises an advisory");
        view.Set(covered with { Layers = [covered.Layers[0] with { Opacity = 0 }] }, -2, 9, false);
        Check(!view.ForegroundCoversText(), "transparent foreground is ignored");
        if (shots == null) return;
        var editor = new Editor(doc);
        editor.SelectItem(Editor.TextStyle);
        editor.Properties.Children.OfType<System.Windows.Controls.Expander>().ElementAt(1).IsExpanded = true;
        Render(editor.Surface, 1220, 810, Shot("word-settings"));
        editor.SelectItem(-1);
        Render(editor.Surface, 1220, 810, Shot("frame-cuts"));
        Render(editor.Surface, 940, 570, Shot("compact"));
        editor.Close();
    }
}
