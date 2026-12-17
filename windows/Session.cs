using System.IO;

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
        return Blank() with
        {
            Title = "方格灯", License = "NOASSERTION", Assets = assets,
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
            var frame = doc.Frame ?? new FrameData { Padding = [8, 8, 8, 8], MinWidth = 120 };
            var recipe = sampling == new Sampling() ? null : sampling;
            next = (next with { Frame = frame with { Asset = hash, Corner = [..corner], Sampling = recipe, Slice = null } }).Pruned();
        }
        Native.Validate(next);
        return next;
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
    public Document? Saved => FileName == null ? null : saved;
    public bool Dirty => !ReferenceEquals(saved, Current);
    public bool CanUndo => past.Count > 0;
    public bool CanRedo => future.Count > 0;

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
            if (remaining >= 0) continue;
            past.RemoveRange(0, i + 1);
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

    // The converted copy is now the active draft. Keep the source entry clean,
    // with the pre-conversion edit available from undo in that draft.
    public void RevertToSaved() => Commit(saved);

    public void Save(string file)
    {
        ulong revision = FileName != null && Dirty ? checked(saved.Revision + 1) : saved.Revision;
        var next = Current with { Revision = revision };
        if (File.Exists(file) && !string.Equals(FileName, file, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择新的文件名。");
        next = next with { Origin = saved.Origin };
        next = next with { Origin = Native.Save(next, file) };
        saved = Current = next;
        FileName = file;
    }
}
