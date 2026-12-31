using NovaStudio;
using System.IO;
using System.IO.Compression;
using System.Windows;

internal static partial class Program
{
    private static void TestEffects(string root)
    {
        // Three one-pixel patches on a two-pixel canvas. Green restores the previous
        // transparent pixel before the third patch replaces red. No looping extension.
        var data = Convert.FromHexString(
            "47494638396102000100810000" + "000000ff000000ff00ffffff" +
            "21f90404050000002c00000000010001000002024c0100" +
            "21f9040c060000002c0100000001000100000202540100" +
            "21f90404070000002c00000000010001000002025401003b");
        var input = Path.Combine(root, "test.gif");
        File.WriteAllBytes(input, data);
        var effect = SkinEffect.Import(input);
        Check(effect.Anchor == 2 && effect.Count == 3, "GIF patch rows");
        var scene = new Rect(2, 4, 200, 30);
        var first = effect.Sample(scene, 0, 0);
        var second = effect.Sample(scene, 50, 0);
        var last = effect.Sample(scene, 110, 0);
        Check(first.Destination.X == scene.Right && first.Next == 50 && second.Next == 60 && last.Next == 0,
            "shared timing and right dock");
        byte[] colors = new byte[8];
        effect.Atlas.CopyPixels(first.Source, colors, 8, 0);
        Check(colors[2] == 255 && colors[0] == 0 && colors[7] == 0, "red + transparent");
        effect.Atlas.CopyPixels(second.Source, colors, 8, 0);
        Check(colors[2] == 255 && colors[5] == 255, "red + green");
        effect.Atlas.CopyPixels(last.Source, colors, 8, 0);
        Check(colors[1] == 255 && colors[7] == 0, "restore-to-previous");
        var bad = data[..^1];
        Reject(() => Gif.Decode(bad));
        bad = [..data]; bad[7] = 255;
        Reject(() => Gif.Decode(bad));
        bad = [..data]; bad[34] = 2;
        Reject(() => Gif.Decode(bad));
        Reject(() => new SkinEffect(effect.Data[..^3]));
        Reject(() => new SkinEffect(new byte[SkinEffect.Limit + 1]));
        var session = new Session(Artwork.Blank());
        session.Commit(session.Current with { Motion = effect });
        session.Undo();
        Check(session.Current.Motion == null, "undo effect");
        session.Redo();
        Check(session.Current.Motion == effect, "redo effect");
        var plugin = Path.Combine(root, "motion.novaplugin");
        session.Save(plugin);
        Check(!session.Pending && Native.Open(plugin).Motion?.Hash == effect.Hash, "standalone plugin retains animation");
        Check(ThemeProject.Open(plugin).Motion?.Hash == effect.Hash, "draft retains animation");
        var copy = Path.Combine(root, "copy.novaplugin");
        Native.Export(Artwork.Sample() with { Motion = effect }, copy, true);
        var reopen = Native.Open(copy);
        Check(reopen.Motion?.Hash == effect.Hash && reopen.Frame != null && reopen.Layers.Length == 2, "static + motion");
        session.Commit(session.Current with { Motion = null });
        session.Save(plugin);
        Check(Native.Open(plugin).Motion == null && ThemeProject.Open(plugin).Motion == null, "remove effect");
        using (var zip = ZipFile.Open(copy, ZipArchiveMode.Update))
        {
            zip.GetEntry("motion.novafx")!.Delete();
            using var entry = zip.CreateEntry("motion.novafx").Open();
            entry.Write([1, 2, 3]);
        }
        Reject(() => Native.Open(copy));
        if (Native.FocusAvailable) TestFocus(root, effect);
    }

    private static void TestFocus(string root, SkinEffect motion)
    {
        var input = Path.Combine(root, "stamp.png");
        var sample = Artwork.Sample();
        File.WriteAllBytes(input, sample.Assets[sample.Layers[0].Asset]);
        var stamp = SkinEffect.Import(input, true);
        Check(stamp.Anchor == 3 && stamp.Count == 1, "single transparent PNG decoration");
        Reject(() => new SkinEffect(stamp.Data));
        Reject(() => new SkinEffect(motion.Data, true));
        Reject(() => SkinEffect.Import(input));
        var dir = Path.Combine(root, "focus.novaplugin");
        var only = Artwork.Blank() with { FocusDecoration = stamp };
        var session = new Session(only);
        session.Save(dir);
        var parsed = Native.Open(dir);
        Check(parsed.Motion == null && parsed.Frame == null && parsed.FocusDecoration?.Hash == stamp.Hash, "focus alone");
        var preview = new Preview();
        preview.Set(parsed, -2, 1, false);
        Check(preview.CanCycle && preview.Official?.Focus != null, "word box present");
        var original = Display.Bounds(preview.Official!.Focus!);
        preview.CycleCandidate();
        var second = Display.Bounds(preview.Official!.Focus!);
        Check(second.X > original.X, "switch simulated selection");
        preview.Set(parsed, -2, 5, false);
        original = Display.Bounds(preview.Official!.Focus!);
        preview.CycleCandidate();
        Check(Display.Bounds(preview.Official!.Focus!).Y > original.Y, "switch vertical selection");
        preview.Set(parsed, -2, 8, false);
        Check(preview.Official?.Focus == null && !preview.CanCycle, "status message has no highlight");
        session.Commit(session.Current with { Motion = motion });
        session.Save(dir);
        Check(ThemeProject.Open(dir).FocusDecoration?.Hash == stamp.Hash && Native.Open(dir).Motion?.Hash == motion.Hash,
            "independent effects survive draft and plugin");
        session.Commit(session.Current with { FocusDecoration = null });
        session.Save(dir);
        parsed = Native.Open(dir);
        Check(parsed.FocusDecoration == null && parsed.Motion != null, "remove highlight only");
        var combined = Path.Combine(root, "combined.novaplugin");
        Native.Export(sample with { FocusDecoration = stamp, Motion = motion }, combined, true);
        parsed = Native.Open(combined);
        Check(parsed.HasEffects && parsed.FocusDecoration != null && parsed.Motion != null && parsed.Frame != null,
            "all three optional assets together");
        var all = Path.Combine(root, "stage-combined.novaplugin");
        var stage = new StageEffect("NOVASTAGE 1\nheight 16\nmeter 0 10 50 6 16 1"u8.ToArray());
        new Session(sample with { Frame = sample.Frame! with { Padding = [2, 16, 2, 2] },
            Motion = motion, FocusDecoration = stamp, Stage = stage }).Save(all);
        foreach (var doc in new[] { Native.Open(all), ThemeProject.Open(all) })
            Check(doc.Motion?.Hash == motion.Hash && doc.FocusDecoration?.Hash == stamp.Hash &&
                doc.Stage?.Hash == stage.Hash, "three independent effects in package and draft");
    }

    // Also exercises the shipped examples through the real importer, plugin writer and reader.
    private static void ExportEffects(string folder, string target)
    {
        Directory.CreateDirectory(target);
        var glass = SkinEffect.Import(Path.Combine(folder, "glass-still.png"), true);
        Check(glass.Anchor == 3 && glass.Count == 1, "single frame PNG example");
        var gif = SkinEffect.Import(Path.Combine(folder, "little-fox.gif"));
        Check(gif.Count > 30 && gif.Anchor == 2, "optimized GIF with partial frames");
        var themes = new (string Name, string Title, string Card, string Focus)[]
        {
            ("little-fox", "小狐伴读", "#FFF1D9", "#FFBC79"),
            ("moon-tide", "月汐", "#151F48", "#A3DBFF"),
            ("plum-rain", "墨落梅开", "#F9F2DE", "#AB3935"),
            ("fireflies", "流萤引蝶", "#0D3739", "#95EBCD"),
            ("starlight", "流体玻璃", "#211D56", "#3B67AD")
        };
        if (File.Exists(Path.Combine(folder, "moon-viewport.novafx")))
            themes = [..themes, ("moon-viewport", "月汐 · 视窗", "#151F48", "#A3DBFF")];
        foreach (var (name, title, card, focus) in themes)
        {
            var fx = SkinEffect.Import(Path.Combine(folder, name + ".novafx"));
            var doc = Artwork.Blank();
            bool light = name is "little-fox" or "plum-rain";
            var colors = doc.Style.Colors;
            colors["card"] = card;
            colors["text"] = light ? "#4E2C1E" : "#F7FCFF";
            colors["dim"] = light ? "#774630" : "#BED7FB";
            colors["alt_fill"] = light ? "#F8E3BBD9" : "#122748C8";
            colors["alt_hover"] = light ? "#F9DDA1" : "#264357";
            colors["blue"] = name switch
            {
                "little-fox" => "#934143", "plum-rain" => "#734039", "fireflies" => "#0C607B",
                "starlight" => "#474493", _ => "#28528F"
            };
            colors["focus"] = focus;
            colors["focus_text"] = name is "plum-rain" or "starlight" ? "#FFF8EB" : "#15263D";
            string? accessory = name switch
            {
                "plum-rain" => "ink-bloom", "starlight" => "liquid-glass", "fireflies" => "butterfly", _ => null
            };
            var focusFx = accessory == null ? null : SkinEffect.Import(Path.Combine(folder, accessory + ".novafx"), true);
            doc = doc with
            {
                Id = "effect-" + name, Title = title, Author = "Nova Studio", License = "NOASSERTION",
                Motion = fx, FocusDecoration = focusFx, Style = doc.Style with
                {
                    Appearance = light ? "light" : "dark", Elements = new(Backdrop: "panel")
                }
            };
            var path = Path.Combine(target, name + ".novaplugin");
            Native.Export(doc, path, false);
            var check = Native.Open(path);
            Check(check.Motion?.Hash == fx.Hash && check.FocusDecoration?.Hash == focusFx?.Hash, name);
            Console.WriteLine($"{title} · {fx.Label} {focusFx?.Label}");
            if (name == "fireflies")
            {
                var editor = new Editor(check);
                Render(editor.Surface, 1194, 717, Path.Combine(target, "studio.png"));
                Render(editor.Surface, 924, 532, Path.Combine(target, "compact.png"));
                editor.Close();
            }
            if (name == "moon-viewport")
            {
                Check(check.Motion!.Viewport, "viewport flag retained");
                var combined = Editor.LoadPanelSample("night") with
                {
                    Id = "studio-starry-sea", Title = "星海夜航",
                    Motion = SkinEffect.Import(Path.Combine(folder, "meteor.novafx")),
                    FocusDecoration = SkinEffect.Import(Path.Combine(folder, "butterfly.novafx"), true)
                };
                string demo = Path.Combine(target, "studio-starry-sea.novaplugin");
                Native.Export(combined, demo, true, true);
                var back = Native.Open(demo);
                Check(back.Motion?.Hash == combined.Motion.Hash && back.FocusDecoration?.Hash == combined.FocusDecoration.Hash &&
                    back.Style.Panel.Mode == "classic" && back.Components.Count == combined.Components.Count, "combined demo");
                var app = new Editor(back);
                Render(app.Surface, 1280, 800, Path.Combine(target, "combined.png"));
                app.Close();
            }
            if (name == "starlight")
            {
                Native.Export(doc with { Id = "focus-only", Title = "流体玻璃 · 纯选框", Motion = null },
                              Path.Combine(target, "focus-only.novaplugin"), false);
            }
        }
    }
}
