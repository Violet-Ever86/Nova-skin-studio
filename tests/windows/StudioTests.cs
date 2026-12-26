using NovaStudio;
using System.IO;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

internal static partial class Program
{
    static void TestCreativeTools(Document sample, string dir)
    {
        var doc = sample with { Layers = [sample.Layers[0], sample.Layers[0] with { Id = "copy" }] };
        var mirror = Artwork.Flip(doc, 0);
        var baked = Artwork.BakeMirrors(mirror);
        Check(mirror.Assets == doc.Assets && !mirror.Layers[1].Mirrored &&
              Artwork.Flip(mirror, 0).Layers.SequenceEqual(doc.Layers), "mirror twice restores shared original");
        Check(!baked.Layers[0].Mirrored && baked.Layers[1] == doc.Layers[1], "mirror only one layer");
        var a = Native.Pixels(doc.Assets[doc.Layers[0].Asset]);
        var b = Native.Pixels(baked.Assets[baked.Layers[0].Asset]);
        int w = a.PixelWidth;
        var pixels = new int[w * a.PixelHeight];
        var flipped = new int[pixels.Length];
        a.CopyPixels(pixels, w * 4, 0);
        b.CopyPixels(flipped, w * 4, 0);
        Check(pixels.Select((p, i) => p == flipped[(i / w + 1) * w - 1 - i % w]).All(x => x), "horizontal reflection of pixels");
        string path = Path.Combine(dir, "mirror.novaplugin");
        Native.Save(mirror, path);
        Check(Native.Open(path).Layers.Length == 2, "baked reflection loads with v1 reader");
        var editor = new Editor(doc);
        editor.SelectItem(0);
        Render(editor.Surface, 1194, 717);
        editor.CanvasView.Begin(editor.CanvasView.Handle(Preview.Tool.Mirror));
        Check(editor.Work.Current.Layers[0].Mirrored && !editor.CanvasView.Dragging, "canvas mirror is a single command");
        editor.Work.Undo();
        editor.SelectItem(0);
        editor.DeleteSelection();
        Check(editor.Work.Current.Layers.Single().Id == "copy" && editor.Work.Current.Frame != null, "only selected decoration removed");
        editor.Work.Undo();
        Check(editor.Work.Current == doc, "undo delete");
        editor.CanvasView.Begin(new System.Windows.Point(0, 0));
        editor.DeleteSelection();
        Check(editor.Work.Current == doc, "empty canvas does not select the frame for deletion");
        editor.SelectItem(-2);
        var grid = (UniformGrid)editor.Properties.Children[^1];
        Check(grid.Columns == 2 && grid.Children.Count == 17 && Editor.ColorFields[0].Label == "选中底色", "paired functional palette");
        Check(ColorPanel.Parse("#11223380") == Color.FromArgb(128, 17, 34, 51) &&
              ColorPanel.Hex(ColorPanel.Parse("#ABCDEF")) == "#ABCDEF", "alpha last");
        string preview = "";
        var panel = new ColorPanel("底色", "#01452380", v => preview = v);
        Check(preview == "#01452380", "preview honors alpha");
        panel.Close();
        editor.Close();
    }
}
