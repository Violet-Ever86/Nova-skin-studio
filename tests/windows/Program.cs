using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Program
{
    static int checks;
    const string Minimum = "1.0.6.3";
    static void Check(bool ok, string name)
    {
        if (!ok) throw new InvalidOperationException(name);
        ++checks;
    }
    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidDataException) { checks++; return; }
        throw new InvalidOperationException("Expected the operation to be rejected");
    }
    static RenderTargetBitmap Render(FrameworkElement view, int width, int height, string? path = null)
    {
        view.Measure(new Size(width, height));
        view.Arrange(new Rect(0, 0, width, height));
        view.UpdateLayout();
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(view);
        if (path != null)
        {
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(path);
            png.Save(stream);
        }
        return bitmap;
    }
    static void TestFiles(Document sample, string dir)
    {
        var doc = Artwork.Blank();
        Native.Validate(doc);
        var corner = sample.Assets[sample.Frame!.Asset];
        doc = Artwork.Import(doc, corner, [0, 0, 9, 9]);
        doc = Artwork.Import(doc, corner);
        Check(doc.Assets.Count == 1 && doc.Layers.Length == 1, "reuse PNG");
        Reject(() => Artwork.Import(doc, corner, [1, 0, 9, 9]));
        Reject(() => Artwork.Import(doc, [1, 2, 3]));
        var session = new Session(doc);
        string path = Path.Combine(dir, "测试 ✨.novaplugin");
        session.Save(path);
        var old = session.Current;
        session.Commit(old with { Title = "B", Author = "作者", Source = "合成图", License = "NOASSERTION" });
        Check(session.Dirty && Native.Open(path).Title == doc.Title, "draft separate");
        session.Undo();
        Check(!session.Dirty && session.CanRedo, "undo to saved");
        session.Redo();
        string other = Path.Combine(dir, "新版.novaplugin");
        File.WriteAllText(other, "other");
        Reject(() => session.Save(other));
        Check(session.Dirty && session.FileName == path && File.ReadAllText(other) == "other", "protect previous save");
        session.Save(path);
        var opened = Native.Open(path);
        Check(opened is { Revision: 2, Author: "作者", Source: "合成图", License: "NOASSERTION" }, "metadata");
        Check(opened.Frame!.Slice!.SequenceEqual(new[] { 8, 8, 8, 8 }) &&
              opened.Layers.Length == 1 && opened.Layers[0].X == doc.Layers[0].X, "reopen installed layers");
        Check(Native.Pixels(opened.Assets[opened.Frame.Asset]).PixelWidth == 17, "assembled PNG");
        session.Undo();
        session.Save(other + ".novaplugin");
        Check(session.Current.Revision == 3 && Native.Open(path).Revision == 2, "revision after undo and save as");
        var dialog = new CornerDialog(corner, [2, 1, 4, 6]);
        Check(dialog.Selection.SequenceEqual(new[] { 2, 1, 4, 6 }), "resample");
        dialog.Close();
    }
    static void TestDecorationQuality(Document sample, string dir)
    {
        // A thin red line every five pixels would disappear under point sampling.
        var pixels = new byte[320 * 240 * 4];
        for (int i = 0; i < pixels.Length; i += 5 * 4)
            pixels[i + 2] = pixels[i + 3] = 255;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(320, 240, 96, 96,
            PixelFormats.Bgra32, null, pixels, 320 * 4)));
        using var buffer = new MemoryStream();
        encoder.Save(buffer);
        var png = buffer.ToArray();
        var doc = Artwork.Import((sample with { Layers = [] }).Pruned(), png);
        var saved = Path.Combine(dir, "保存.novaplugin");
        new Session(doc).Save(saved);
        var reopened = Native.Open(saved);
        var layer = reopened.Layers.Single();
        Check(layer.OriginalWidth == 64 && reopened.Assets[layer.Asset].SequenceEqual(png),
              "Fresh PNG retains its original bytes and logical size on save");
        Document Publish(Document input, string name)
        {
            var file = Path.Combine(dir, name + ".novaplugin");
            Native.Export(input, file, true);
            return Native.Open(file);
        }
        var direct = Publish(doc, "direct");
        var again = Publish(reopened, "reopened");
        var output = again.Layers.Single();
        Check(output.OriginalWidth == 64 && output.Asset == direct.Layers.Single().Asset &&
              output.Asset == Publish(again, "repeat").Layers.Single().Asset,
              "Saving and republishing must not compound losses");
        var image = Native.Pixels(again.Assets[output.Asset]);
        Check(image.PixelWidth == 128 && image.PixelHeight == 96,
              "Publish at twice the logical width");
        var scan = new byte[128 * 4];
        image.CopyPixels(new Int32Rect(0, 0, 128, 1), scan, scan.Length, 0);
        Check(Enumerable.Range(0, 64).All(x => scan[8*x + 3] == 102 && scan[8*x + 7] == 0),
              "Transparent stripes retain their coverage after publishing");
        var resized = Artwork.Replace(reopened, 0, layer with { Scale = 0.25 });
        var other = Path.Combine(dir, "resized.novaplugin");
        Native.Save(resized, other);
        var larger = Native.Open(other).Layers.Single();
        Check(larger.OriginalWidth == 80 && larger.Asset == layer.Asset,
              "Changing only scale must not bake a smaller PNG");
    }
    static void TestSampling(Document sample, string dir, string? screenshot)
    {
        var png = sample.Assets[sample.Frame!.Asset];
        var view = new Preview();
        int[] box = [0, 0, 9, 4];
        static byte[] Pixels(BitmapSource image)
        {
            var bytes = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(bytes, image.PixelWidth * 4, 0);
            return bytes;
        }
        for (int side = 0; side < 8; side++)
        {
            var mode = side < 4 ? new Sampling(side, 6, side % 2 == 0) : new Sampling(side);
            var doc = Artwork.Import(sample, png, box, mode);
            var path = Path.Combine(dir, $"sample-{side}.novaplugin");
            new Session(doc).Save(path);
            var reopened = Native.Open(path);
            Check(reopened.Frame?.Slice != null, $"sample {side} assembled");
            var size = Native.SampleSize(box, mode);
            var preview = Native.Sample(png, box, mode);
            Check(size.Width == preview.PixelWidth && size.Height == preview.PixelHeight, $"sample {side} size");
            var dialog = new CornerDialog(png, box, mode);
            Check(dialog.Selection.SequenceEqual(box) && dialog.Sampling == mode, $"resample {side}");
            if (side == 0 && screenshot != null) Render((FrameworkElement)dialog.Content, 884, 631, screenshot);
            dialog.Close();
            int old = view.Decodes;
            view.Set(reopened, -1, 1, false);
            Render(view, 640, 430);
            Check(view.Decodes > old, $"sample {side} invalidates previous slices");
            int loaded = view.Decodes;
            view.Set(reopened, -1, 2, false);
            Check(view.Decodes == loaded, $"sample {side} reuses slices");
            string plugin = path + ".copy.novaplugin";
            Native.Export(reopened, plugin, true);
            using var zip = ZipFile.OpenRead(plugin);
            using var stream = zip.GetEntry("frame.png")!.Open();
            using var buffer = new MemoryStream();
            stream.CopyTo(buffer);
            Check(Pixels(Native.Pixels(buffer.ToArray())).SequenceEqual(Pixels(preview)), $"sample {side} export");
        }
        Reject(() => Native.SampleSize([0, 0, 1, 3], new Sampling(0)));
        Reject(() => Artwork.Import(sample, png, box, new Sampling(3, 257)));
    }
    static void TestExport(Document sample, string dir)
    {
        var doc = sample with { Source = "private/local/path", Author = "作者" };
        foreach (var images in new[] { false, true })
        {
            string path = Path.Combine(dir, images ? "grid-lamp-static.novaplugin" : "grid-lamp-base.novaplugin");
            Native.Export(doc, path, images);
            Reject(() => Native.Export(doc, path, !images));
            using var zip = ZipFile.OpenRead(path);
            Check(zip.Entries.Count == (images ? 8 : 4), "plugin count");
            using var docReader = new StreamReader(zip.GetEntry("README.md")!.Open());
            string readme = docReader.ReadToEnd();
            Check(readme.Contains("![候选窗预览](preview.png)") && !readme.Contains("private"), "plugin readme");
            using var image = zip.GetEntry("preview.png")!.Open();
            using var preview = new MemoryStream();
            image.CopyTo(preview);
            var bitmap = Native.Pixels(preview.ToArray());
            Check(bitmap.PixelWidth <= 768 && bitmap.PixelHeight <= 512, "plugin preview");
            using var reader = new StreamReader(zip.GetEntry("manifest.yaml")!.Open());
            var manifest = reader.ReadToEnd();
            Check(manifest.Contains($"min_nova: \"{Minimum}\"\n"), "export target");
            Check(!manifest.Contains("private") && !manifest.Contains("source:") && !manifest.Contains("capabilities:"), "private fields");
            foreach (var entry in zip.Entries.Where(e => e.Name != "manifest.yaml"))
            {
                using var bytes = entry.Open();
                var digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
                Check(entry.Name == entry.FullName && manifest.Contains($"  {entry.Name}: {digest}\n"), "plugin digest");
            }
            Check((zip.GetEntry("skin.yaml") != null) == images && zip.GetEntry("project.json") == null, "plugin type");
        }
        var savedPath = Path.Combine(dir, "saved-static.novaplugin");
        Native.Save(doc with { Source = "" }, savedPath);
        var opened = Native.Open(savedPath);
        var plainPath = Path.Combine(dir, "reopened-base.novaplugin");
        var imagePath = Path.Combine(dir, "reopened-image.novaplugin");
        Native.Export(opened, plainPath, false);
        Native.Export(opened, imagePath, true);
        Check(Native.Open(plainPath).Origin!.Id != opened.Origin!.Id &&
              Native.Open(imagePath).Origin!.Id == opened.Origin.Id, "separate variants after reopen");
        Reject(() => Native.Export(doc, Path.Combine(dir, "private.novaplugin"), true, true));
        Reject(() => Native.Export(Artwork.Blank(), Path.Combine(dir, "no-frame.novaplugin"), true));
        var newer = doc with { Origin = new("", "", "1.0.1", ["min_nova: \"1.0.7\""]) };
        string keep = Path.Combine(dir, "newer.novaplugin");
        Native.Export(newer, keep, true);
        Check(Native.Open(keep).Origin!.ManifestLines.Contains("min_nova: \"1.0.7\""), "preserve higher version");
    }
    static void TestReadme(Document sample, string dir)
    {
        string FileFor(string stem) => Path.Combine(dir, stem + ".novaplugin");
        var doc = sample with { Title = "星_灯", Source = "画师 *星*" };
        Native.Save(doc, FileFor("auto"));
        var opened = Native.Open(FileFor("auto"));
        Check(opened.Readme == null, "recognize native automatic README with escaped credit");
        const string custom = "# 龙娘 🐉\r\n\r\n- **画师**\r\n![效果](preview.png)\r\n[首页](https://example.org/)";
        var session = new Session(opened, FileFor("auto"));
        session.Commit(opened with { Readme = custom });
        session.Undo();
        Check(!session.Dirty && session.Current.Readme == null, "undo README");
        session.Redo();
        session.Save(FileFor("auto"));
        var edited = Native.Open(FileFor("auto"));
        Check(edited.Readme == custom && edited.Revision == opened.Revision + 1, "save Markdown and CRLF unchanged");
        var library = new Library(session);
        library.SaveAs(FileFor("second"));
        Check(Native.Open(FileFor("second")).Readme == custom, "save as retains README");
        Native.Export(edited, FileFor("shared"), false, true);
        Check(Native.Open(FileFor("shared")).Readme == custom, "share custom Markdown with base variant");
        Native.Export(edited, FileFor("hidden"), true);
        var hidden = Native.Open(FileFor("hidden"));
        Check(hidden.Source == "" && hidden.Readme == null, "default to automatic text without source");
        Native.Export(edited, FileFor("explicit"), true, false, true);
        Check(Native.Open(FileFor("explicit")).Readme == custom, "explicitly share Markdown only");
        Check(PluginReadme.ClientText(custom) == "# 龙娘 🐉\r\n\r\n- **画师**\r\n[首页](https://example.org/)",
              "preview only removes standalone packaged picture");
        string limit = new string('龙', PluginReadme.Limit / 3) + "a";
        Native.Save(sample with { Readme = limit }, FileFor("max"));
        Check(Native.Open(FileFor("max")).Readme == limit, "UTF8 byte limit on new project");
        foreach (string bad in new[] { " \n", "A\0B", "\ud800", limit + "x" })
            Reject(() => Native.Save(sample with { Readme = bad }, FileFor("bad-readme")));
        using (var zip = ZipFile.Open(FileFor("second"), ZipArchiveMode.Update))
        {
            zip.GetEntry("README.md")!.Delete();
            using var stream = zip.CreateEntry("README.md").Open();
            stream.Write("modified"u8);
        }
        Reject(() => Native.Open(FileFor("second")));
    }

    static void TestCanvas(Document sample)
    {
        var view = new Preview();
        var work = new Session(sample);
        int selected = 0, edits = 0;
        view.Edited += next => { work.Commit(next); edits++; };
        void Draw()
        {
            view.Set(work.Current, selected, 0, false);
            Render(view, 640, 430);
        }
        Draw();
        int initialHeight = view.Official == null ? 62 : 64;
        Check(view.Frame == new Rect(-8, -8, 120, initialHeight) &&
              view.Layers[0] == new Rect(108, initialHeight / 2 - 14, 16, 12), "sample layout");
        int decodes = view.Decodes;
        var center = view.Screen(new Point(116, initialHeight / 2 - 8));
        Check(view.Begin(center), "select lamp");
        for (int i = 1; i <= 40; ++i) view.Update(center + new Vector(i, -i));
        Check(!work.Dirty, "motion only changes preview");
        view.Finish(false);
        Check(edits == 1 && work.Current.Layers[0] is { X: 22, Y: -10 }, "single undo step");
        work.Undo(); Draw();
        var rotate = view.Handle(Preview.Tool.Rotate);
        var resize = view.Handle(Preview.Tool.Scale);
        Check(view.Begin(rotate), "grab rotation handle");
        var d = rotate - center;
        var turn = new RotateTransform(45, center.X, center.Y);
        view.Update(turn.Transform(rotate));
        Render(view, 640, 430);
        Check((view.Handle(Preview.Tool.Rotate) - turn.Transform(rotate)).Length < 0.001 &&
              (view.Handle(Preview.Tool.Scale) - turn.Transform(resize)).Length < 0.001,
              "handles follow tilted image without scaling");
        view.Update(center + 1.5 * (turn.Transform(rotate) - center));
        Check((view.Handle(Preview.Tool.Rotate) - turn.Transform(rotate)).Length < 0.001, "rotation ignores radius");
        view.Update(center + new Vector(-d.Y, d.X));
        view.Finish(false);
        Check(Math.Abs(work.Current.Layers[0].Angle - 180) < 0.001 &&
              work.Current.Layers[0].Scale == sample.Layers[0].Scale, "clockwise without scaling");
        work.Undo(); Draw();
        var scale = view.Handle(Preview.Tool.Scale);
        view.Begin(scale);
        view.Update(center + 2 * (scale - center));
        view.Finish(true);
        Check(!work.Dirty && edits == 2 && view.Layers[0].Width == 16, "escape");
        view.Begin(scale);
        view.Update(center + 2 * (scale - center));
        view.Finish(false);
        Check(work.Current.Layers[0].Scale == 4 && view.Layers[0].Width == 32, "scale");
        selected = -1;
        Draw();
        var bottom = view.Handle(Preview.Tool.Bottom);
        view.Begin(bottom);
        view.Update(bottom + new Vector(0, 8 * view.Zoom));
        view.Finish(false);
        Check(view.Frame.Height == initialHeight + 16 && work.Current.Frame!.Corner == sample.Frame!.Corner, "resize keeps source");
        view.Begin(view.Handle(Preview.Tool.Top), true);
        Check(work.Current.Frame!.Height == 0 && view.Decodes == decodes, "reset without decoding");
        var tilted = sample.Layers[0] with { Angle = 45, X = 56, Scale = 4 };
        view.Set(Artwork.Replace(sample, 0, tilted), 0, 0, false);
        Render(view, 640, 430);
        var corner = view.Screen(view.Layers[0].TopLeft) + new Vector(2, 2);
        Check(!view.Begin(corner), "empty bounding corner is outside tilted image");
        var tiltedBox = view.Layers[0];
        Check(view.Begin(view.Screen(tiltedBox.TopLeft + new Vector(tiltedBox.Width, tiltedBox.Height) / 2)),
              "tilted layer remains selectable");
        view.Finish(true);
        for (int scene = 0; scene < 4; scene++)
        {
            view.Set(sample with { Frame = sample.Frame! with { Layout = "layered" } }, -2, scene, true);
            Check(view.Frame.Width == (view.Official == null ? new[] { 120, 244, 204, 244 }[scene]
                : Math.Max(120, view.MainRegion.Width + 16)) && view.Frame.Y == view.MainRegion.Top - 8, "direction");
            var bitmap = Render(view, 732, 420);
            var pixels = new byte[4];
            var clip = view.Screen(new Point(view.Frame.Right + 7, view.Frame.Y + 24));
            bitmap.CopyPixels(new Int32Rect((int)clip.X, (int)clip.Y, 1, 1), pixels, 4, 0);
            Check(pixels[3] == 0 || scene >= 2, $"screen clipping {scene}, alpha {pixels[3]}");
        }
    }
    static void TestTransparentLayer(Document sample)
    {
        var view = new Preview();
        int picked = -1;
        view.SelectionChanged += index => picked = index;
        void Draw(Document doc, int selection = -2)
        {
            view.Set(doc, selection, 1, false);
            Render(view, 640, 430);
        }
        Point LampCenter()
        {
            var r = view.Layers[0];
            return view.Screen(new Point(r.X + r.Width / 2, r.Y + r.Height / 2));
        }

        var lamp = sample.Layers[0] with { Opacity = 0 };
        Draw(Artwork.Replace(sample, 0, lamp));
        double zoom = view.Zoom;
        var origin = view.Screen(new Point());
        Check(view.Begin(LampCenter()) && picked == 1, "transparent lamp lets clicks reach the glow");
        view.Finish(true);

        var distant = Artwork.Replace(sample, 0, lamp with { X = 512 });
        Draw(distant);
        Check(view.Zoom == zoom && view.Screen(new Point()) == origin, "hidden lamp leaves fit unchanged");
        Draw(distant, 0);
        Check(view.Zoom < zoom && view.Begin(LampCenter()), "selected transparent lamp stays editable");
        view.Finish(true);
        Draw(Artwork.Replace(distant, 0, distant.Layers[0] with { Opacity = 0.01 }));
        Check(view.Zoom < zoom && view.Begin(LampCenter()) && picked == 0, "faint lamp fits and receives clicks");
        view.Finish(true);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32,
            null, new byte[16], 8)));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        var blank = Artwork.Import(sample, stream.ToArray());
        blank = Artwork.Replace(blank, 2, blank.Layers[2] with { X = 512 });
        Draw(sample);
        double reference = view.Zoom;
        Draw(blank);
        Check(view.Zoom == reference, "transparent PNG does not expand the preview");
        Draw(blank, 2);
        Check(view.Zoom < reference, "transparent PNG can still be selected from the sidebar");
        Draw(Artwork.Replace(distant, 0, lamp with { X = 512, Opacity = 0.001 }));
        Check(view.Zoom == zoom, "opacity rounding to zero leaves fit unchanged");
    }
    static void TestLibraryWindow(Document sample, string folder, string? image)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var editor = new Editor(sample);
        var first = editor.Work;
        editor.Works.Save(Path.Combine(folder, "方格灯.novaplugin"));
        editor.SwitchWork(() => editor.Works.New(Artwork.Blank()));
        var second = editor.Work;
        editor.Commit(second.Current with { Title = "青蓝" });
        Click(editor.ShowLibrary);
        Check(!editor.ApplyButton.IsEnabled && editor.LibraryItems.Children.Count == 2, "unsaved cannot apply");
        Click((Button)editor.LibraryItems.Children[0]);
        Check(editor.Work == first && second.Dirty && editor.CanvasView.Layers.Length == 2, "library selects and renders");
        Click(editor.ApplyButton);
        editor.Commit(first.Current with { Title = "方格灯 · 新配色" });
        Check(editor.Works.Active == first.Saved && editor.Works.Dirty.Count() == 2, "apply is a saved snapshot");
        Render(editor.Surface, 1194, 717, image);
        Render(editor.Surface, 924, 532);
        Check(editor.CanvasView.ActualWidth > 340 && editor.SaveApplyButton.ActualWidth >= 85, "library compact layout");
        Click(editor.SaveApplyButton);
        Check(editor.Works.Active?.Revision == 2 && editor.Works.Active == first.Current, "save and simulate");
        Click(editor.DefaultButton);
        Check(editor.Works.Active == null && !editor.DefaultButton.IsEnabled, "default restored");
        string path = Path.Combine(folder, "第三份.novaplugin");
        Native.Save(Artwork.Blank() with { Title = "第三份" }, path);
        editor.Scan(folder);
        var item = editor.LibraryItems.Children.OfType<Button>().Single(x => Equals(x.Tag, path));
        Click(item);
        Check(editor.Work.Current.Title == "第三份" && editor.CanvasView.Layers.Length == 0, "open from directory");
        Click((Button)editor.LibraryItems.Children[1]);
        Check(editor.Work == second && editor.Work.Current.Title == "青蓝", "draft restored");
        second.Undo();
        Click(editor.BackToLayers);
        Check(editor.LayerPanel.Visibility == Visibility.Visible && !editor.Works.Dirty.Any(), "return to layers");
        editor.Close();
    }
    static void TestPluginRoundTrip(string dir, string? input, string? output)
    {
        var plugin = Path.Combine(dir, "first.novaplugin");
        Native.Export(Artwork.Sample(), plugin, true);
        var opened = Native.Open(plugin);
        var work = new Session(opened, plugin);
        var library = new Library(work);
        var layer = opened.Layers[0];
        work.Commit(Artwork.Replace(opened, 0, layer with { X = layer.X + 7 }));
        library.Save();
        var edited = Native.Open(plugin);
        Check(edited.Origin!.Id == opened.Origin!.Id && edited.Revision == 2 &&
              edited.Layers[0].X == layer.X + 7 && edited.Frame!.Slice!.SequenceEqual(opened.Frame!.Slice!) &&
              edited.Layers[1].Asset == opened.Layers[1].Asset, "plugin edit and reopen");
        var other = Path.Combine(dir, "fork.novaplugin");
        library.SaveAs(other);
        Check(Native.Open(other).Origin!.Id != edited.Origin.Id, "save as gives independent plugin");
        var external = Path.Combine(dir, "external.novaplugin");
        File.Copy(plugin, external);
        using (var archive = ZipFile.Open(external, ZipArchiveMode.Update))
        {
            archive.GetEntry("theme.yaml")!.Delete();
            using var writer = new StreamWriter(archive.CreateEntry("theme.yaml").Open());
            writer.WriteLine("name: modified");
        }
        Reject(() => Native.Open(external));
        using (var archive = ZipFile.Open(external, ZipArchiveMode.Update))
            archive.CreateEntry("../outside.png");
        Reject(() => Native.Open(external));
        Reject(() => Native.Open(plugin + ".other"));
        var blank = Path.Combine(dir, "blank.novaplugin");
        Native.Export(Artwork.Blank(), blank, false);
        Check(Native.Open(blank).Frame == null, "open base plugin");
        if (input == null || output == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        var imported = Native.Open(input);
        var published = Path.Combine(Path.GetDirectoryName(output)!, "optimized.novaplugin");
        Native.Export(imported, published, true);
        var optimized = Native.Open(published);
        Check(optimized.Frame!.Asset == imported.Frame!.Asset && optimized.Layers.Length == imported.Layers.Length &&
              optimized.Layers.Zip(imported.Layers).All(pair =>
                  pair.First.OriginalWidth == pair.Second.OriginalWidth &&
                  pair.First.X == pair.Second.X && pair.First.Y == pair.Second.Y &&
                  pair.First.Side == pair.Second.Side && pair.First.Align == pair.Second.Align &&
                  Native.Pixels(optimized.Assets[pair.First.Asset]).PixelWidth <= 2 * pair.First.OriginalWidth),
              "export retains layout at bounded resolution");
        var editor = new Editor(imported, input);
        Render(editor.Surface, 1194, 717);
        Check(editor.LayerItems.Children.Count == imported.Layers.Length + 1, "loaded frame and layers");
        foreach (int scenario in new[] { 1, 3, Preview.SettingsScene, Preview.ListScene, 6, 7, 8 })
        {
            var b = (Button)editor.Scenes.Children[scenario];
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Render(editor.Surface, 1194, 717, Path.Combine(Path.GetDirectoryName(output)!, $"sample-{scenario}.png"));
            Console.WriteLine($"Preview {scenario}: {editor.MeasureText.Text}");
        }
        Check(!editor.Work.Dirty, "previewing another layout does not edit the skin");
        editor.SelectItem(0);
        Render(editor.Surface, 1194, 717);
        editor.Work.Commit(Artwork.Replace(imported, 0, imported.Layers[0] with { X = imported.Layers[0].X + 1 }));
        editor.Works.SaveAs(output);
        var reopened = Native.Open(output);
        Check(reopened.Layers[0].X == imported.Layers[0].X + 1 && reopened.Layers.Length == imported.Layers.Length &&
              reopened.Layers.Zip(imported.Layers).All(pair => pair.First.Asset == pair.Second.Asset &&
              pair.First.OriginalWidth == pair.Second.OriginalWidth) && imported.Frame!.Asset == reopened.Frame!.Asset &&
              imported.Frame.Slice!.SequenceEqual(reopened.Frame.Slice!), "external theme original artwork and layout");
        editor.Works.Drafts[0].Undo();
        editor.Close();

        var pinned = new Editor(imported, input);
        var rowStyle = new InputRows(14, 5, true);
        pinned.Commit(imported with { Title = imported.Title.Split('·')[0] + "·拼音定位",
            Frame = imported.Frame with { Padding = [57, 4, 29, 0] }, Style = imported.Style with { Rows = rowStyle } });
        var folder = Path.GetDirectoryName(output)!;
        var fixedFile = Path.Combine(folder, "pinned.novaplugin");
        pinned.Works.SaveAs(fixedFile);
        var loaded = Native.Open(fixedFile);
        Check(loaded.Style.Rows == rowStyle && loaded.Origin!.Id != imported.Origin!.Id &&
            loaded.Layers.Length == imported.Layers.Length &&
            loaded.Layers.Zip(imported.Layers).All(pair => pair.First.Asset == pair.Second.Asset &&
                pair.First.Side == pair.Second.Side && pair.First.Align == pair.Second.Align &&
                pair.First.X == pair.Second.X && pair.First.Y == pair.Second.Y),
            "fixed plugin preserves layers under a new id");
        pinned.Works.Drafts[0].Undo();
        pinned.Close();
        var display = new Editor(loaded, fixedFile);
        display.SelectItem(Editor.TextStyle);
        ((Button)display.Scenes.Children[3]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Render(display.Surface, 1194, 784, Path.Combine(folder, "pinned.png"));
        display.Close();
    }

    static void TestLayoutModes(Document sample)
    {
        var frame = sample.Frame! with { Height = 73, Layout = "layered", Padding = [57, 28, 29, 28] };
        var style = sample.Style with { Font = new ThemeFont(Size: 16), RowHeight = 1.5, ChipHeight = 1.5 };
        var doc = sample with { Frame = frame, Style = style };
        var view = new Preview();
        view.Set(doc, 0, 1, false);
        Check(view.Frame.Height == (view.Official == null ? 138 : 142), "preedit, gap and chip, including the two content edges");
        int decodes = view.Decodes;
        var original = view.Layers[0];
        var pinned = view.Reanchor(0, "right", "start");
        var changed = Artwork.Replace(doc, 0, pinned);
        view.Set(changed, 0, 1, false);
        Check(view.Layers[0] == original && pinned.Angle == doc.Layers[0].Angle, "pin rotated layer without jumping");
        double top = original.Top - view.Frame.Top;
        view.Set(changed, 0, Preview.SettingsScene, false);
        Render(view, 640, 430);
        Check(view.Frame.Height == (view.Official == null ? 202 : 206) && view.Layers[0].Top - view.Frame.Top == top, "three entries plus preedit");
        view.Set(changed, 0, Preview.ListScene, true);
        Render(view, 640, 430);
        Check(view.Frame.Height == 232 && view.Frame.Left == -57 && view.Layers[0].Top - view.Frame.Top == top,
              "plain list includes all rows and preserves insets and upper anchor");
        Check(view.Decodes == decodes, "switching list samples reuses source bitmaps");
        var last = view.Reanchor(0, "left", "end");
        double foot = view.Frame.Bottom - view.Layers[0].Bottom;
        view.Set(Artwork.Replace(changed, 0, last), 0, 1, false);
        Check(view.Frame.Bottom - view.Layers[0].Bottom == foot, "bottom anchor follows height");
        view.Set(doc with { Frame = frame with { Layout = "classic", Height = 0 } }, -1, Preview.ListScene, false);
        Check(view.Frame.Height == 232, "automatic list height includes upper and lower insets");
        view.Set(doc with { Style = style with { RowHeight = 2 } }, -1, Preview.ListScene, false);
        Check(view.Frame.Height == 287, "custom row spacing affects every candidate");
        view.Set(Artwork.Blank(), -2, Preview.SettingsScene, false);
        Render(view, 420, 336);
        Check(view.Frame.Height == (view.Official == null ? 144 : 146), "base settings preview includes both 10 px edges");

        var floating = doc.Layers[0] with { Side = "right", Align = "center", X = 0, Y = -16 };
        var editor = new Editor(Artwork.Replace(doc, 0, floating));
        editor.SelectItem(0);
        var before = editor.CanvasView.Layers[0];
        var beforeHeight = editor.CanvasView.Frame.Height;
        var pin = editor.Properties.Children.OfType<Panel>().SelectMany(p => p.Children.OfType<Button>())
            .Single(button => Equals(button.Content, "就近贴角"));
        pin.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.Work.Current.Layers[0] is { Side: "right", Align: "start" } &&
              editor.CanvasView.Layers[0] == before, "pin near top right without moving the artwork");
        ((Button)editor.Scenes.Children[Preview.ListScene]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.CanvasView.Layers[0].Top == before.Top, "pin stays near the top after changing scenes");
        editor.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.Work.Current.Layers[0] == floating && editor.CanvasView.Layers[0].Top == before.Top + (editor.CanvasView.Frame.Height - beforeHeight) / 2,
              "one undo restores the centered anchor and offsets in the taller scene");
        editor.Close();
    }

    static void TestTextPanel(Document sample, string dir, string? shots)
    {
        static IEnumerable<Control> Inputs(DependencyObject parent)
        {
            foreach (var child in LogicalTreeHelper.GetChildren(parent).OfType<DependencyObject>())
            {
                if (child is ComboBox or TextBox) yield return (Control)child;
                else foreach (var input in Inputs(child)) yield return input;
            }
        }
        var editor = new Editor(sample);
        editor.TextButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Expander Section(string name) => editor.Properties.Children.OfType<Expander>().Single(e => name.Equals(e.Header));
        Check(!Section("正文").IsExpanded && !Section("词块与备选").IsExpanded &&
              !Section("样式").IsExpanded, "text settings start collapsed");
        if (shots != null) Render(editor.Surface, 1194, 717, Path.Combine(shots, "collapsed.png"));
        Section("正文").IsExpanded = true;
        if (shots != null) Render(editor.Surface, 924, 532, Path.Combine(shots, "body.png"));
        Section("样式").IsExpanded = true;
        var controls = Inputs(editor.Properties).ToDictionary(System.Windows.Automation.AutomationProperties.GetName);
        void Type(string label, string text)
        {
            var input = (TextBox)controls[label];
            input.Text = text;
            input.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, input, editor.CanvasView)
                { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
        }
        void Pick(string label, string family)
        {
            var box = (ComboBox)controls[label];
            var entry = SystemFontsList.Find(family);
            Check(entry != null && box.Items.Contains(entry), "installed family " + family);
            box.SelectedItem = entry;
        }
        Pick("中文字体", "Microsoft YaHei UI");
        Pick("英文字体", "Consolas");
        Type("候选字号", "18");
        Type("水平偏移", "5");
        Type("垂直偏移", "-3");
        var edited = editor.Work.Current;
        Check(edited.Style.Font == new ThemeFont(SystemFontsList.Find("Microsoft YaHei UI")!.Name,
              Size: 18, Latin: SystemFontsList.Find("Consolas")!.Name), "independent installed fonts");
        Check(edited.Frame!.Padding.SequenceEqual(new[] {13, 5, 3, 11}) &&
              editor.CanvasView.Frame.TopLeft == new Point(-13, -5), "move body while keeping outer size");
        Render(editor.Surface, 1194, 717, shots == null ? null : Path.Combine(shots, "fonts.png"));
        Type("水平偏移", "-129");
        Type("候选字号", "41");
        Check(editor.Work.Current == edited, "reject invalid input");
        editor.Work.Undo();
        Check(editor.Work.Current.Frame!.Offset(1) == 0, "position undo");
        editor.Work.Redo();
        ((ComboBox)controls["排列方式"]).SelectedIndex = 1;
        Check(Section("正文").IsExpanded && Section("样式").IsExpanded, "keep both groups open after changing layout");
        controls = Inputs(editor.Properties).ToDictionary(System.Windows.Automation.AutomationProperties.GetName);
        Type("编码行字号", "12");
        Type("两行间距", "9");
        Type("两行间距", "-1");
        Type("编码行字号", "41");
        var rows = new InputRows(12, 9, true);
        Check(editor.Work.Current.Style.Rows == rows, "reject invalid gap and size");
        editor.SelectItem(Editor.TextStyle);
        Section("正文").IsExpanded = false;
        Check(Section("样式").IsExpanded, "collapse the text settings independently");
        Render(editor.Surface, 1194, 770, shots == null ? null : Path.Combine(shots, "rows.png"));
        var plugin = Path.Combine(dir, "typography.novaplugin");
        editor.Work.Save(plugin);
        var roundTrip = Native.Open(plugin);
        Check(roundTrip.Style.Font == edited.Style.Font && roundTrip.Frame!.Padding.SequenceEqual(edited.Frame.Padding),
              "save and reload typography");
        Check(roundTrip.Style.Rows == rows, "open with the same preedit order");
        var preview = new Preview();
        foreach (var scene in new[] { 1, 3, Preview.SettingsScene })
        {
            preview.Set(roundTrip with { Frame = roundTrip.Frame! with { Height = 140 } }, -1, scene, false);
            Check(preview.Frame.Left == -13 && preview.Frame.Top <= -5 && preview.InputOrigin == new Point(8, 8)
                && preview.CandidateOrigin == new Point(8, 41), "left aligned rows across directions and list");
        }
        preview.Set(edited, -1, 3, false);
        Check(preview.InputOrigin.Y > preview.CandidateOrigin.Y, "automatic upward order");
        var plain = Path.Combine(dir, "typography-base.novaplugin");
        Native.Export(roundTrip, plain, false);
        var reopenedBase = Native.Open(plain);
        Check(reopenedBase.Style.Rows == rows && reopenedBase.Style.Font == edited.Style.Font, "export imported fonts without a frame");
        preview.Set(reopenedBase, -1, 3, false);
        Check(preview.Frame.TopLeft == new Point(0, 0) && preview.InputOrigin == new Point(8, 8), "base fallback without image padding");
        var unknown = new ThemeFont("Missing Example Font", "", 16.5);
        var missing = new Editor(roundTrip with { Style = roundTrip.Style with { Font = unknown } });
        missing.SelectItem(Editor.TextStyle);
        var choice = Inputs(missing.Properties).OfType<ComboBox>().Single(box =>
            System.Windows.Automation.AutomationProperties.GetName(box) == "中文字体");
        Check(choice!.Text.Contains("本机缺失") && missing.Work.Current.Style.Font == unknown,
              "keep unavailable family without substituting");
        missing.Close();

        Section("样式").IsExpanded = false;
        Section("词块与备选").IsExpanded = true;
        var before = editor.Work.Current.Style;
        void ReadControls() => controls = Inputs(editor.Properties).ToDictionary(System.Windows.Automation.AutomationProperties.GetName);
        ReadControls();
        Check(((ComboBox)controls["底板范围"]).Text == "自动", "auto backdrop depends on layout");
        Type("行高", "1.57");
        Type("词块高度", "2.5");
        Type("底板圆角", "24");
        Type("词块圆角", "0");
        Type("词块间距", "0");
        var geometry = editor.Work.Current;
        Check(geometry.Style is { RowHeight: 1.57, ChipHeight: 2.5, CardRadius: 24, ChipRadius: 0, ColumnGap: 0 },
            "editable decimal heights, square corners and gapless blocks");
        Type("行高", "1.09");
        Type("词块高度", "2.51");
        Type("底板圆角", "24.1");
        Type("词块圆角", "17");
        Type("词块间距", "-1");
        Check(editor.Work.Current == geometry && ((TextBox)controls["行高"]).Text == "1.57",
            "invalid metrics restore the current values without an undo step");
        ((ComboBox)controls["单字选中"]).SelectedItem = "反色";
        ReadControls();
        ((ComboBox)controls["预测列"]).SelectedItem = "虚线框";
        var changed = editor.Work.Current.Style;
        Check(Section("词块与备选").IsExpanded && changed.Elements is { SelectedChar: "invert", PreviewAlt: "dashed" },
            "legacy selection and prediction styles remain editable");
        Render(editor.Surface, 1194, 770, shots == null ? null : Path.Combine(shots, "word-fields.png"));
        var metricsFile = Path.Combine(dir, "word-fields.novaplugin");
        editor.Work.Save(metricsFile);
        foreach (var copy in new[] { Native.Open(metricsFile), ThemeProject.Open(metricsFile) })
            Check(copy.Style is { RowHeight: 1.57, ChipHeight: 2.5, CardRadius: 24, ChipRadius: 0, ColumnGap: 0 } &&
                  copy.Style.Elements == changed.Elements && copy.Style.Edge == 8, "plugin and draft preserve seven edits and explicit edge");
        var reset = ((Panel)Section("词块与备选").Content).Children.OfType<Panel>()
            .SelectMany(p => p.Children.OfType<Button>()).Single(b => Equals(b.Content, "恢复本组默认值"));
        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.Work.Current.Style == before, "reset seven values and preserve other settings");
        editor.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.Work.Current.Style == changed, "undo the group reset in one step");
        editor.RedoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.Work.Current.Style == before, "redo the group reset");
        ReadControls();
        ((ComboBox)controls["底板范围"]).SelectedItem = "主词块和编码行";
        editor.SetPanelMode("input_box");
        ReadControls();
        Check(!controls.ContainsKey("底板范围") && editor.Work.Current.Style.Elements.Backdrop == "main_row",
            "input box forces a full backdrop while preserving the saved choice");
        editor.SetPanelMode("classic");
        ReadControls();
        Check(((ComboBox)controls["底板范围"]).Text == "主词块和编码行", "restore the saved backdrop in classic mode");
        editor.Work.MarkUnchanged();
        editor.Close();
    }

    static void Appearance(Document sample, string dir)
    {
        var layer = sample.Layers[0] with { Avoid = "left", Side = "left", X = 30 };
        var style = sample.Style with { Rows = new(13.5, 4.5, true),
            Elements = new("main_row", "dot", "square", "line", "apostrophe"),
            Font = new("Example", "Mono", 17, "Latin"), ColumnGap = 14, ChipRadius = 4.5,
            Colors = new(sample.Style.Colors) { ["connector"] = "#99AABB80" } };
        var doc = Artwork.Replace(sample, 0, layer) with { Style = style,
            Frame = sample.Frame! with { Layout = "layered" } };
        var path = Path.Combine(dir, "v1.novaplugin");
        Native.Save(doc, path);
        var saved = Native.Open(path);
        Check(saved.Style.Elements == style.Elements &&
            saved.Style.Rows == style.Rows && saved.Style.Font == style.Font && saved.Style.ChipRadius == 4.5 &&
            saved.Style.Colors["connector"] == "#99AABB80", "appearance round trip");
        using (var zip = ZipFile.OpenRead(path))
        {
            string Read(string name) { using var r = new StreamReader(zip.GetEntry(name)!.Open()); return r.ReadToEnd(); }
            Check(zip.GetEntry("typography.yaml") == null && !Read("theme.yaml").Contains("shape:") &&
                Read("manifest.yaml").Contains($"min_nova: \"{Minimum}\"") &&
                Read("skin.yaml").Contains("wrap: main_row") && Read("skin.yaml").Contains("avoid: left") &&
                Read("skin.yaml").Contains("frame_padding: [40, 8, 8, 8]"), "canonical v1 names and padding");
        }
        var view = new Preview();
        view.Set(saved, -1, 1, false);
        Check(view.Frame.Left == -40, "restored avoidance");
        var editor = new Editor(saved);
        editor.SelectItem(0);
        var avoid = editor.Properties.Children.OfType<DockPanel>().Select(r => (Control)r.Children[1]).OfType<ComboBox>()
            .Single(c => System.Windows.Automation.AutomationProperties.GetName(c) == "自动避让");
        avoid.SelectedIndex = 0;
        Check(editor.Work.Current.Layers[0].Avoid == "none" && editor.CanvasView.Frame.Left == 0, "disable avoidance");
        editor.UndoButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(editor.CanvasView.Frame.Left == -40 && editor.Work.Current.Layers[0].Avoid == "left", "undo avoidance");
        editor.Close();
        var moved = Artwork.Replace(saved, 0, saved.Layers[0] with { X = 24 });
        view.Set(moved, -1, 1, false);
        Check(view.Frame.Left == -34, "allow shrink after reopen");
        view.Set(Artwork.Replace(saved, 0, saved.Layers[0] with { X = 36 }), -1, 1, false);
        Check(view.Frame.Left == -46, "grow after reopen");
        view.Set(saved, -1, 6, false);
        Render(view, 620, 320);
        Check(view.MainRegion == view.PanelRegion && view.Frame.Height >= view.CandidateOrigin.Y + 2 * 36,
            "all main rows wrapped");
        view.Set(saved, -1, 7, false);
        Render(view, 620, 320);
        Check(view.Frame.Right < view.PanelRegion.Right && view.Frame.Bottom < view.PanelRegion.Bottom,
            "predictions stay outside the main row");
        view.Set(saved with { Frame = saved.Frame! with { Padding = [8,28,8,28] } }, -1, 7, false);
        if (view.Official == null)
            Check(view.AlternativeRegion.Top > view.Frame.Bottom, "fallback prediction clearance");
        else
        {
            Check(!view.AlternativeRegion.IsEmpty && view.AlternativeRegion.Bottom > view.MainRegion.Bottom &&
                  view.PredictionCrossesFrame, "report crossing without shifting the prediction");
            view.Set(saved with { Frame = saved.Frame! with { Layout = "classic" } }, -1, 7, false);
            Check(!view.PredictionCrossesFrame && view.Frame.Contains(view.AlternativeRegion),
                "panel wrap encloses the prediction");
        }
        view.Set(saved, -1, 8, false);
        Render(view, 620, 320);
        Check(view.MainRegion == view.PanelRegion && view.Frame.Contains(view.PanelRegion), "text card");
        Reject(() => Native.Save(Artwork.Replace(doc, 0, layer with { X = 450 }), Path.Combine(dir, "oversize.novaplugin")));
        Reject(() => Native.Validate(Artwork.Replace(doc, 0, layer with { Avoid = "up" })));
        Reject(() => Native.Validate(doc with { Style = style with { Elements = style.Elements with { Divider = "bar" } } }));
        string ThemeFile(string name, string skinExtra = "", bool typography = false)
        {
            var target = Path.Combine(dir, name + ".novaplugin");
            using var zip = ZipFile.OpenRead(path);
            using var output = ZipFile.Open(target, ZipArchiveMode.Create);
            var manifest = new System.Text.StringBuilder("id: example\ntype: theme\napi_version: 1\nname: Example\nversion: 1.0.2\nfiles:\n");
            void Add(string file, byte[] bytes)
            {
                using var s = output.CreateEntry(file).Open();
                s.Write(bytes);
                manifest.Append($"  {file}: {Native.Digest(bytes)}\n");
            }
            if (skinExtra.Length != 0) Add("theme.yaml", "version: 1\n"u8.ToArray());
            else Add("theme.yaml", "version: 1\nshape:\n  edge: 8\ncolors:\n  preedit: \"#145ABC\"\n  divider: \"#FFFFFF80\"\nstyle:\n  divider: line\n"u8.ToArray());
            if (typography) Add("typography.yaml", "version: 1\nfixed: 1\nx: 65\ny: 12\n"u8.ToArray());
            Add("skin.yaml", System.Text.Encoding.UTF8.GetBytes("version: 1\nlayout: layered\nframe: frame.png\nslice: [8,8,8,8]\npadding: [8,28,8,8]\n" + skinExtra));
            using var buffer = new MemoryStream();
            using (var input = zip.GetEntry("frame.png")!.Open()) input.CopyTo(buffer);
            Add("frame.png", buffer.ToArray());
            using var writer = new StreamWriter(output.CreateEntry("manifest.yaml").Open());
            writer.Write(manifest.ToString());
            return target;
        }
        var fresh = Artwork.Blank().Style;
        var omitted = Native.Open(ThemeFile("beta15-defaults", "decorations: []\n")).Style;
        foreach (var defaults in new[] { fresh, omitted })
            Check(defaults is { Edge: 10, ColumnGap: 12, CardRadius: 10, RowHeight: 1.5, ChipHeight: 1.6,
                    ChipRadius: 6, Elements: { SelectedChar: "underline", PreviewAlt: "solid" }, Panel.ItemGap: null },
                "new and imported defaults follow beta.15 without forcing item_gap");
        var compatible = Native.Open(ThemeFile("beta8-aliases"));
        Check(compatible.Frame!.Layout == "layered" && compatible.Frame.Padding.SequenceEqual(new[] {8,28,8,8}) &&
              compatible.Style.Edge == 8 && compatible.Style.Colors["preedit"] == "#145ABC" &&
              compatible.Style.Elements.Divider == "line", "Beta.8 alias input");
        var roundTrip = Path.Combine(dir, "canonical-copy.novaplugin");
        Native.Save(compatible, roundTrip);
        Check(Native.Open(roundTrip).Origin!.Id == compatible.Origin!.Id, "keep compatible plugin identity");
        foreach (var invalid in new[] {ThemeFile("old-rows", typography: true),
            ThemeFile("old-pinyin", "pinyin: \"#145ABC\"\n"), ThemeFile("old-divider", "divider: \"#FFFFFF80\"\n")})
        {
            var before = File.ReadAllBytes(invalid);
            Reject(() => Native.Open(invalid));
            Check(before.SequenceEqual(File.ReadAllBytes(invalid)), "unsupported theme left intact");
        }
    }

    static void TestPreview(Document sample, string dir)
    {
        var view = new Preview();
        bool required = Environment.GetEnvironmentVariable("STUDIO_REQUIRE_NOVA_UI") == "1";
        var styled = sample with { Style = sample.Style with {
            Elements = new(Backdrop: "main_row", Divider: "line", Separator: "dot") } };
        for (int scene = 0; scene < 9; ++scene)
        {
            view.Set(styled, -2, scene, false);
            Render(view, 640, 420);
            if (view.Official is not { } display)
            {
                Check(!required, $"missing official layout for scene {scene}");
                continue;
            }
            Check(display.Runs.Length != 0 && display.Backdrop != null &&
                  Display.Bounds(display.Backdrop) == view.MainRegion, $"engine regions {scene}");
            Check((scene == 8) == (display.Hits.Length == 0), $"engine input regions {scene}");
            if (scene == 7)
            {
                Check(display.Path.Length != 0 && display.Divider != null && display.Hits.Any(h => h.Action == 1),
                    "prediction branches, divider and alternative hits");
                var prediction = view.AlternativeRegion;
                view.Set(styled with { Frame = styled.Frame! with { Layout = "layered", Height = 220 } }, -2, 7, false);
                Check(view.AlternativeRegion == prediction, "artwork never moves official candidate positions");
            }
        }

        var layer = sample.Layers[0] with { Side = "top", X = 0, Y = -6, Align = "repeat", Spacing = 23, Count = 5 };
        var doc = Artwork.Replace(sample, 0, layer);
        view.Set(doc, -2, 0, false);
        Render(view, 660, 400);
        Check(view.Copies(0) == 5 && view.Instance(0, 4).X == view.Frame.X + 92, "repeat start positions");
        var center = view.Screen(view.Instance(0, 3).TopLeft + new Vector(8, 6));
        Document? edited = null;
        view.Edited += next => edited = next;
        Check(view.Begin(center), "select the fourth copy");
        view.Update(center + new Vector(3, 2) * view.Zoom);
        view.Finish(false);
        Check(edited != null && Math.Abs(edited.Layers[0].X - 3) < 1e-8 &&
            Math.Abs(edited.Layers[0].Y + 4) < 1e-8 && Math.Abs(view.Instance(0, 1).X - view.Frame.X - 26) < 1e-8,
            "drag any copy to move the whole layer");
        Check(view.Reanchor(0, "left", "repeat").Align == "start" && !Clearance.Supports(layer, "right")
            && Clearance.Supports(layer, "top"), "vertical edge and clearance");
        foreach (string mode in new[] { "repeat", "space-between", "stretch" })
        {
            var changed = Artwork.Replace(doc, 0, layer with { Align = mode, Side = "bottom" });
            var path = Path.Combine(dir, "placement-" + mode + ".novaplugin");
            Native.Save(changed, path);
            var loaded = Native.Open(path);
            var saved = loaded.Layers[0];
            Check(saved.Align == mode && saved.Spacing == 23 && saved.Count == 5,
                "spacing and count survive " + mode);
            view.Set(loaded, 0, 0, false);
            Render(view, 660, 400);
            if (mode == "space-between")
                Check(view.Copies(0) == 5 && view.Instance(0, 4).Right == view.Frame.Right, "flush outer copies");
            if (mode == "stretch")
                Check(view.Copies(0) == 1 && view.Layers[0].Width == view.Frame.Width &&
                      view.Layers[0].Height == 12, "stretch preserves height");
        }
        view.Set(Artwork.Replace(doc, 0, layer with { Scale = 20 }), -2, 0, false);
        Check(view.Copies(0) == 0, "oversized repeat is hidden");
        view.Set(Artwork.Replace(doc, 0, layer with { Scale = 20, Align = "space-between" }), -2, 0, false);
        Check(view.Copies(0) == 1 && view.Layers[0].Left == view.Frame.Left - 20, "oversized singleton centered");
        Reject(() => Native.Validate(Artwork.Replace(doc, 0, layer with { Side = "right" })));
        Reject(() => Native.Validate(Artwork.Replace(doc, 0, layer with { Spacing = 3 })));
        Reject(() => Native.Validate(Artwork.Replace(doc, 0, layer with { Count = 65 })));
    }

    static void TestSubmission(Document sample, string dir)
    {
        string FileFor(string name) => Path.Combine(dir, name + ".novaplugin");
        var doc = sample with { Author = "工坊测试", License = "CC0-1.0", Source = "合成素材" };
        var meta = new ExportMetadata("1.0.0-beta.1", "绿色 #1：方格灯 & 光晕");
        Native.Export(doc, FileFor("submission"), true, true, true, meta);
        var opened = ThemePackage.Open(FileFor("submission"), forMarket: true);
        Check(opened.Origin!.Version == meta.Version && opened.Origin.Description == meta.Description,
            "pre-release metadata round trip");
        Native.Export(opened, FileFor("updated"), true, true, true, new("1.0.0", "新版"));
        var updated = ThemePackage.Open(FileFor("updated"), forMarket: true);
        Check(updated.Origin!.Version == "1.0.0" && updated.Origin.Id == opened.Origin.Id &&
            updated.Origin.Description == "新版", "release upgrade keeps ID and replaces description");
        var session = new Session(updated, FileFor("updated"));
        session.Commit(updated with { Title = "方格灯 2" });
        Check(session.Snapshot().Origin!.Version == "1.0.1" && session.Dirty, "predict next without saving draft");
        Native.Export(updated, FileFor("market-base"), false, true, true, new("2.0", "基础配色"));
        var plain = ThemePackage.Open(FileFor("market-base"), forMarket: true);
        Check(plain.Frame == null && plain.Origin!.Id != updated.Origin.Id &&
            plain.Origin.Version == "2.0", "base variant with chosen version");
        Native.Export(doc, FileFor("offline"), true);
        Reject(() => ThemePackage.Open(FileFor("offline"), forMarket: true));
        Reject(() => Native.Export(doc, FileFor("invalid-version"), false, metadata: new("2\nid: bad", "test")));
        Check(!File.Exists(FileFor("invalid-version")), "invalid version never published");
        const string registry = "{\"plugins\":[{\"id\":\"a\",\"version\":\"1.0\"}]}";
        Check(MarketSubmission.Published(registry, "new") == null &&
            MarketSubmission.VersionError("1.0.0", MarketSubmission.Published(registry, "a")) != null &&
            MarketSubmission.VersionError("1.0.0", "1.0.0-rc.2") == null &&
            PluginVersion.Compare("1.0-beta.10", "1.0-beta.2") > 0 &&
            PluginVersion.Compare("1.0-alpha.9", "1.0-beta.1") < 0 &&
            PluginVersion.Compare("1.0-beta.5", "1.0-rc.1") < 0, "market version ordering");
        const string link = "https://example.org/灯.novaplugin?a=1&b=2";
        var form = new Uri(MarketSubmission.FormUrl("灯 & 月", link, "预览\n#1 &terms=true"));
        var query = System.Web.HttpUtility.ParseQueryString(form.Query);
        Check(form.Host == "github.com" && query["template"] == "submit-plugin.yml" &&
            query["title"] == "[插件投稿] 灯 & 月" && query["url"] == link &&
            query["notes"] == "预览\n#1 &terms=true" && query["terms"] == null, "encoded form leaves authorization to author");
        foreach (var invalid in new[] { "http://example.org/a.novaplugin", "https://github.com/a/b/blob/main/a.novaplugin",
                  "https://example.com/download", "https://user:password@example.org/p.novaplugin" })
            Reject(() => MarketSubmission.FormUrl("test", invalid, ""));
    }

    [STAThread]
    static void Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var temp = Directory.CreateTempSubdirectory("studio-tests-");
        try
        {
            if (args is ["--test-github", var plugin, var folder])
            {
                var doc = ThemeProject.Open(plugin);
                var plan = SubmissionPlan.Scan(plugin);
                var info = new SubmissionInfo(doc.Title, doc.Author, doc.Origin!.Description, doc.Origin.Version,
                    doc.Source, doc.License, true, true, true, doc.Readme);
                var pack = plan.Build(Path.Combine(temp.FullName, "official.zip"), info);
                var community = plan.Build(Path.Combine(temp.FullName, "community.zip"), info with { Official = false });
                TestGitHub(pack, community, temp.FullName, folder);
                return;
            }
            if (args is ["--test-gallery-v2", var galleryRoot, var package])
            {
                TestPublicGalleryV2(galleryRoot, package, temp.FullName);
                Console.WriteLine($"Gallery V2 passed {checks} checks.");
                return;
            }
            if (args is ["--convert-gallery", var input, var output])
            {
                ConvertGallery(input, output);
                return;
            }
            if (args is ["--effect-examples", var effects, var target])
            {
                ExportEffects(effects, target);
                return;
            }
            if (args is ["--region-examples", var assets, var demo, var dest])
            {
                ExportRegionExamples(assets, demo, dest);
                return;
            }
            if (args is ["--panel-examples", var panels])
            {
                TestPanelEditor(temp.FullName, panels);
                return;
            }
            if (args is ["--test-theme-open"] or ["--test-theme-open", _])
            {
                if (args.Length == 2) OpenThemePreview(args[1]);
                TestThemeFonts(temp.FullName);
                Console.WriteLine($"Theme open passed {checks} checks.");
                return;
            }
            if (args is ["--test-preedit-font", var skin, var destination])
            {
                TestPreeditFont(Native.Open(skin), temp.FullName, destination);
                Console.WriteLine($"Windows input font passed {checks} checks.");
                return;
            }
            if (args is ["--test-stage-package", var sourcePackage, var copyPackage])
            {
                TestStagePackage(sourcePackage, copyPackage);
                Console.WriteLine($"Stage round trip passed {checks} checks.");
                return;
            }
            if (args is ["--test-effects"])
            {
                TestStage(temp.FullName);
                if (Native.EffectsAvailable) TestEffects(temp.FullName);
                if (Native.TargetsAvailable) TestRegionEffects(temp.FullName);
                Console.WriteLine($"Windows effects passed {checks} checks.");
                return;
            }
            Check(Editor.TitleForVersion("1.0.6.3") == "星语皮肤工坊 · 正式版 1.0.6.3", "stable title");
            Check(Editor.TitleForVersion("1.0.6.3-dev.1") == "星语皮肤工坊 · 实验版 1.0.6.3-dev.1", "motion-dev title");
            if (Environment.GetEnvironmentVariable("STUDIO_REQUIRE_NOVA_FX") == "1")
                Check(Native.EffectsAvailable && Native.TargetsAvailable, "local build needs effects and region targets");
            TestPanelEditor(temp.FullName);
            PanelPreviewTests();
            TestStage(temp.FullName);
            if (Native.EffectsAvailable) TestEffects(temp.FullName);
            if (Native.TargetsAvailable) TestRegionEffects(temp.FullName);
            var sample = Artwork.Sample();
            Native.Validate(sample);

            var fixture = Path.Combine(temp.FullName, "many-layers.novaplugin");
            var layered = sample with
            {
                Author = "测试作者", License = "CC0-1.0", Source = "方格灯测试样例", Readme = "# 七层装饰",
                Layers = Enumerable.Range(0, 7).Select(i => sample.Layers[i % 2] with { Id = $"lamp-{i}", X = i * 4 }).ToArray()
            };
            Native.Export(layered, fixture, true, true);
            var seven = Native.Open(fixture);
            Check(seven.Frame != null && seven.Layers.Length == 7 && !string.IsNullOrWhiteSpace(seven.Readme),
                  "fixture opens with a frame, seven decorations and README");
            var copyPath = Path.Combine(temp.FullName, "many-layers-copy.novaplugin");
            Native.Export(seven, copyPath, true, true);
            var sevenCopy = Native.Open(copyPath);
            Check(sevenCopy.Origin!.Id == seven.Origin!.Id && sevenCopy.Readme == seven.Readme &&
                  sevenCopy.Author == seven.Author && sevenCopy.Source == seven.Source &&
                  sevenCopy.License == seven.License, "multi-layer fixture keeps identity, credits and README");
            TestPreview(sample, temp.FullName);
            Appearance(sample, temp.FullName);
            TestFiles(sample, temp.FullName);
            TestSubmission(sample, temp.FullName);
            TestDesignSchemas(temp.FullName);
            TestPluginRoundTrip(temp.FullName, args.ElementAtOrDefault(3), args.ElementAtOrDefault(4));
            TestSampling(sample, temp.FullName, args.Length >= 1 ? Path.Combine(Path.GetDirectoryName(args[0])!, "sampling.png") : null);
            TestDecorationQuality(sample, temp.FullName);
            TestExport(sample, args.Length >= 3 ? Directory.CreateDirectory(args[2]).FullName : temp.FullName);
            TestPreeditFont(sample, temp.FullName);
            TestTextPanel(sample, args.ElementAtOrDefault(2) ?? temp.FullName,
                          args.Length > 0 ? Path.GetDirectoryName(args[0]) : null);
            TestReadme(sample, temp.FullName);
            TestCanvas(sample);
            TestCreativeTools(sample, temp.FullName);
            TestThemeFonts(temp.FullName);
            TestProjects(sample, temp.FullName);
            TestLayoutModes(sample);
            TestTransparentLayer(sample);
            checks += LibraryTests.Run();
            TestLibraryWindow(sample, temp.FullName, args.Length >= 1 ? Path.Combine(Path.GetDirectoryName(args[0])!, "library.png") : null);
            var editor = new Editor(sample);
            Render(editor.Surface, 1194, 717, args.FirstOrDefault());
            Check(editor.LayerItems.Children.Count == 3, "frame and two layers");
            editor.SelectItem(0);
            Render(editor.Surface, 924, 532, args.ElementAtOrDefault(1));
            Check(editor.CanvasView.ActualWidth > 380, "compact layout");
            editor.SelectItem(-2);
            Render(editor.Surface, 1194, 717, args.Length > 0 ? Path.Combine(Path.GetDirectoryName(args[0])!, "palette.png") : null);
            editor.ShowInTaskbar = false;
            editor.ShowActivated = false;
            editor.Opacity = 0;
            editor.Show();
            editor.UpdateLayout();
            Check(editor.IsLoaded && editor.CanvasView.ActualHeight > 0, "WPF startup");
            var name = (TextBox)((DockPanel)editor.Properties.Children[1]).Children[1];
            name.Text = "新的作品";
            name.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, name, editor.CanvasView)
                            { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            Check(editor.Work.Current.Title == "新的作品" && editor.Work.Dirty, "field commit");
            editor.Work.Save(Path.Combine(temp.FullName, "窗口.novaplugin"));
            Check(Native.Open(editor.Work.FileName!).Title == "新的作品", "save after field commit");
            editor.Close();
            Console.WriteLine($"Windows editor passed {checks} checks.");
        }
        finally { temp.Delete(true); app.Shutdown(); }
    }
}
