using System.IO;
using System.Windows.Media.Imaging;

namespace NovaStudio;

internal static class Artwork
{
    public static Document Blank() => new()
    {
        Style = new() { Colors = new()
        {
            ["blue"] = "#3260A0", ["purple"] = "#784C96", ["orange"] = "#95431F", ["green"] = "#226955",
            ["chip_text"] = "#F2FAFF", ["focus"] = "#FFCE54", ["focus_text"] = "#15263D",
            ["alt_fill"] = "#203853", ["alt_hover"] = "#2C4C64", ["card"] = "#15263D",
            ["text"] = "#F2FAFF", ["dim"] = "#A4C3DA", ["share"] = "#47D7C1", ["branch"] = "#6994B1"
        } }
    };

    public static Document Sample()
    {
        var assets = new Dictionary<string, byte[]>();
        string Load(string name)
        {
            using var input = typeof(Artwork).Assembly.GetManifestResourceStream($"sample.{name}.png")
                ?? throw new InvalidDataException($"缺少示例素材 {name}");
            var bytes = new byte[input.Length];
            input.ReadExactly(bytes);
            string id = Native.Digest(bytes);
            assets.Add(id, bytes);
            return id;
        }
        var blank = Blank();
        return blank with
        {
            Title = "方格灯", License = "NOASSERTION", Assets = assets,
            Style = blank.Style with { Edge = 8 }, // Keep the original grid-lamp fixture geometry.
            Frame = new() { Asset = Load("corner"), Corner = [0, 0, 9, 9], Padding = [8, 8, 8, 8], MinWidth = 120 },
            Layers = [new() { Id = "lamp", Asset = Load("lamp"), Angle = 90, Scale = 2, X = 12 },
                      new() { Id = "glow", Asset = Load("glow"), Plane = "background", X = 12 }]
        };
    }

    public static byte[] ReadPng(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length is 0 or > 16 * 1024 * 1024) throw new InvalidDataException("请选择不超过 16 MiB 的静态 PNG。");
        var bytes = new byte[input.Length];
        input.ReadExactly(bytes);
        return bytes;
    }

    public static Document Import(Document doc, byte[] png, int[]? corner = null, Sampling? sampling = null)
    {
        string hash = Native.Digest(png);
        var assets = new Dictionary<string, byte[]>(doc.Assets);
        assets.TryAdd(hash, png);
        var next = doc with { Assets = assets };
        if (corner == null)
        {
            var bitmap = Native.Pixels(png);
            double fit = Math.Min(1, 64.0 / Math.Max(bitmap.PixelWidth, bitmap.PixelHeight));
            next = next with { Layers = [..doc.Layers, new() { Asset = hash, Scale = fit }] };
        }
        else
        {
            var frame = doc.Frame ?? doc.Frameless ?? new FrameData { Padding = [8, 8, 8, 8], MinWidth = 120 };
            var recipe = sampling == new Sampling() ? null : sampling;
            next = (next with { Frameless = null, Frame = frame with { Asset = hash, Corner = [..corner], Sampling = recipe, Slice = null } }).Pruned();
        }
        Native.Validate(next);
        return next;
    }

    public static Document Flip(Document doc, int index) =>
        Replace(doc, index, doc.Layers[index] with { Mirrored = !doc.Layers[index].Mirrored });

    // Only bake into the plugin copy. Originals can be shared by unrelated layers.
    public static Document BakeMirrors(Document doc)
    {
        if (!doc.Layers.Any(l => l.Mirrored)) return doc;
        var assets = new Dictionary<string, byte[]>(doc.Assets);
        var flipped = new Dictionary<string, string>();
        var layers = doc.Layers.Select(layer =>
        {
            if (!layer.Mirrored) return layer;
            if (!flipped.TryGetValue(layer.Asset, out var hash))
            {
                var image = Native.Pixels(assets[layer.Asset]);
                int w = image.PixelWidth, h = image.PixelHeight;
                var pixels = new int[w * h];
                image.CopyPixels(pixels, w * 4, 0);
                for (int y = 0; y < h; y++) Array.Reverse(pixels, y * w, w);
                var bitmap = BitmapSource.Create(w, h, 96, 96, image.Format, null, pixels, w * 4);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bitmap));
                using var stream = new MemoryStream();
                png.Save(stream);
                var bytes = stream.ToArray();
                flipped[layer.Asset] = hash = Native.Digest(bytes);
                assets.TryAdd(hash, bytes);
            }
            return layer with { Asset = hash, Mirrored = false };
        }).ToArray();
        return (doc with { Layers = layers, Assets = assets }).Pruned();
    }

    public static Document Replace(Document doc, int index, LayerData layer)
    {
        if (layer == doc.Layers[index]) return doc;
        LayerData[] layers = [..doc.Layers];
        layers[index] = layer;
        return doc with { Layers = layers };
    }
}

// Originals are shared by snapshots. Revision numbers advance only after a successful save.
internal sealed class Session(Document initial, string? path = null)
{
    private readonly List<Document> past = [];
    private readonly Stack<Document> future = [];
    private Document saved = initial;
    public Document Current { get; private set; } = initial;
    public string? FileName { get; private set; } = path;
    internal string? Home { get; set; }
    internal bool Pending => saved.Local.Pending != null;
    public Document? Saved => FileName == null ? null : saved;
    public bool Dirty => !ReferenceEquals(saved, Current);
    public bool CanUndo => past.Count > 0;
    public bool CanRedo => future.Count > 0;

    internal void MarkUnchanged() => Current = saved;

    public void Commit(Document next)
    {
        if (next == Current) return;
        future.Clear();
        past.Add(Current);
        Current = next;
        // Bound both command count and retained PNG bytes, even after repeated imports.
        var seen = new HashSet<byte[]>();
        long remaining = 192L * 1024 * 1024;
        for (int i = past.Count; i >= 0; --i)
        {
            var doc = i == past.Count ? Current : past[i];
            foreach (var data in doc.Assets.Values)
                if (seen.Add(data)) remaining -= data.Length;
            if (doc.Motion is { } fx && seen.Add(fx.Data)) remaining -= fx.Footprint;
            if (doc.FocusDecoration is { } focus && seen.Add(focus.Data)) remaining -= focus.Footprint;
            if (doc.Stage is { } stage && seen.Add(stage.Data)) remaining -= stage.Data.Length;
            if (remaining >= 0) continue;
            past.RemoveRange(0, Math.Min(past.Count, i + 1));
            break;
        }
        if (past.Count > 80) past.RemoveAt(0);
    }

    public void Undo()
    {
        if (!CanUndo) return;
        future.Push(Current);
        Current = past[^1];
        past.RemoveAt(past.Count - 1);
    }

    public void Redo()
    {
        if (!CanRedo) return;
        past.Add(Current);
        Current = future.Pop();
    }

    public Document Snapshot()
    {
        var origin = saved.Origin;
        bool changed = FileName != null && Dirty;
        if (changed && origin != null && ThemeProject.Root(FileName!) == null)
            origin = origin with { Version = PluginVersion.Next(origin.Version) };
        return Current with { Local = saved.Local, Revision = changed ? checked(saved.Revision + 1) : saved.Revision, Origin = origin };
    }

    public void Save(string file)
    {
        var next = Snapshot();
        if (File.Exists(file) && !string.Equals(FileName, file, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择新的文件名。");
        bool same = string.Equals(FileName, file, StringComparison.OrdinalIgnoreCase);
        if (same && !Dirty && !Pending && File.Exists(file) && File.Exists(ThemeProject.DraftPath(file)) &&
            File.Exists(Path.ChangeExtension(file, ".png")))
        {
            ThemeProject.VerifyCurrent(saved, file);
            return;
        }
        if (!same) next = next with { Local = new() };
        if (same && !string.IsNullOrEmpty(next.Origin?.Hash) && !File.Exists(file))
            throw new InvalidDataException("原插件已移动，请另存为。");
        next = ThemeProject.Save(next, file);
        saved = Current = next;
        FileName = file;
    }
}
