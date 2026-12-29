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
    }

    // Also exercises the shipped examples through the real importer, plugin writer and reader.
    private static void ExportEffects(string folder, string target)
    {
        Directory.CreateDirectory(target);
        var gif = SkinEffect.Import(Path.Combine(folder, "little-fox.gif"));
        Check(gif.Count > 30 && gif.Anchor == 2, "optimized GIF with partial frames");
        var themes = new (string Name, string Title, string Card, string Focus)[]
        {
            ("little-fox", "小狐伴读", "#FFF1D9", "#FFBC79"),
            ("moon-tide", "月汐", "#151F48", "#A3DBFF"),
            ("plum-rain", "墨落梅开", "#F9F2DE", "#AB3935"),
            ("fireflies", "流萤引蝶", "#0D3739", "#95EBCD"),
            ("starlight", "流体玻璃", "#211D56", "#8ECDFF")
        };
        foreach (var (name, title, card, focus) in themes)
        {
            var fx = SkinEffect.Import(Path.Combine(folder, name + ".novafx"));
            var doc = Artwork.Blank();
            bool light = name is "little-fox" or "plum-rain";
            var colors = doc.Style.Colors;
            colors["card"] = card;
            colors["text"] = light ? "#4E2C1E" : "#F7FCFF";
            colors["dim"] = light ? "#774630" : "#BED7FB";
            colors["alt_fill"] = light ? "#F8E3BB" : "#1D3450";
            colors["alt_hover"] = light ? "#F9DDA1" : "#264357";
            colors["blue"] = name switch
            {
                "little-fox" => "#86411F", "plum-rain" => "#734039", "fireflies" => "#17615B",
                "starlight" => "#474493", _ => "#28528F"
            };
            colors["focus"] = focus;
            colors["focus_text"] = name == "plum-rain" ? "#FFF5E4" : "#15263D";
            doc = doc with
            {
                Id = "effect-" + name, Title = title, Author = "Nova Studio", License = "NOASSERTION",
                Motion = fx, Style = doc.Style with
                {
                    Appearance = light ? "light" : "dark", Elements = new(Backdrop: "panel")
                }
            };
            var path = Path.Combine(target, name + ".novaplugin");
            Native.Export(doc, path, false);
            Check(Native.Open(path).Motion?.Hash == fx.Hash, name);
            Console.WriteLine($"{title} · {fx.Label}");
        }
    }
}
