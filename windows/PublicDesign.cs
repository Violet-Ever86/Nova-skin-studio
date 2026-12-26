using System.IO;
using System.Text.Json;

namespace NovaStudio;

// Public designs share only visible content. Neither draft state nor local filenames are serialized.
internal sealed record PublicDesign(int Schema, string Version, Document Doc, InputRows Rows, Elements Elements,
    double ColumnGap, double CardRadius, double RowHeight, double ChipHeight, double ChipRadius,
    bool[] Mirrors, Dictionary<string, string> Images)
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true, NewLine = "\n", IgnoreReadOnlyProperties = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(System.Text.Unicode.UnicodeRanges.All)
    };
    internal static readonly JsonSerializerOptions Metadata = new(Json) { IgnoreReadOnlyProperties = false };
    internal static bool IsDesign(string? file) => string.Equals(Path.GetFileName(file), "design.json", StringComparison.OrdinalIgnoreCase);

    internal static PublicDesign Create(Document edited, Document product, IReadOnlyList<PublicFile> files,
        string prefix, Action<string, byte[]> write)
    {
        var publicPng = files.Where(f => f.Name.StartsWith("materials/") && f.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .GroupBy(f => f.Hash).ToDictionary(g => g.Key, g => g.First().Name);
        var visible = edited.Layers.Where(l => l.Opacity > 0).ToArray();
        bool Available(string hash) => publicPng.ContainsKey(hash) || product.Assets.ContainsKey(hash);
        var frame = edited.Frame is { } original && Available(original.Asset) ? original : product.Frame;
        var layers = visible.Length != product.Layers.Length ? product.Layers :
            visible.Select((layer, i) => Available(layer.Asset) ? layer : product.Layers[i]).ToArray();
        var doc = edited with { Id = product.Origin!.Id, Revision = 1, Frame = frame, Layers = layers,
            Assets = [], Origin = null, Local = new(), Readme = null };
        var images = new Dictionary<string, string>();
        foreach (var hash in doc.References())
        {
            if (!publicPng.TryGetValue(hash, out string? path))
            {
                path = prefix + "assets/" + hash + ".png";
                write(path, product.Assets[hash]);
            }
            images.Add(hash, path);
        }
        var style = edited.Style;
        return new(1, product.Origin.Version, doc, style.Rows, style.Elements, style.ColumnGap, style.CardRadius,
            style.RowHeight, style.ChipHeight, style.ChipRadius, layers.Select(l => l.Mirrored).ToArray(), images);
    }

    internal static PublicDesign Parse(byte[] data, string name)
    {
        var design = Gallery.Parse<PublicDesign>(data);
        var d = design.Doc;
        if (data.Length > 4 << 20 || design.Schema != 1 || d == null || !Gallery.Id(d.Id) ||
            string.IsNullOrWhiteSpace(design.Version) || string.IsNullOrWhiteSpace(d.Title) ||
            d.Style?.Colors == null || d.Layers is not { Length: <= 256 } || design.Rows == null ||
            design.Elements == null || design.Mirrors?.Length != d.Layers.Length ||
            design.Images is not { Count: <= 128 } || d.Layers.Any(l => l == null || l.Opacity <= 0) ||
            !d.References().SetEquals(design.Images.Keys))
            throw new InvalidDataException("案例格式无效。");
        PluginVersion.Revision(design.Version);
        foreach (var (hash, path) in design.Images)
            if (!new GalleryFile(path, hash).Valid() || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                !(path.StartsWith("materials/", StringComparison.Ordinal) || path == name[..^"design.json".Length] + "assets/" + hash + ".png"))
                throw new InvalidDataException("案例图片路径无效。");
        return design;
    }

    internal static Document Open(string file)
    {
        var folder = Directory.GetParent(Path.GetFullPath(file))!;
        if (!IsDesign(file) || folder.Parent?.Name != "examples" || folder.Parent.Parent is not { } root)
            throw new InvalidDataException("请从主题的 examples 子目录打开 design.json。");
        string name = "examples/" + folder.Name + "/design.json";
        byte[] Read(string relative, int limit)
        {
            string path = root.FullName;
            foreach (var part in relative.Split('/'))
            {
                path = Path.Combine(path, part);
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("案例不接受链接。");
            }
            using var stream = File.OpenRead(path);
            if (stream.Length <= 0 || stream.Length > limit) throw new InvalidDataException("案例文件超出限制。");
            byte[] bytes = new byte[stream.Length];
            stream.ReadExactly(bytes);
            return bytes;
        }
        var design = Parse(Read(name, 4 << 20), name);
        var d = design.Doc;
        var assets = new Dictionary<string, byte[]>();
        int remaining = 192 << 20;
        foreach (var (hash, path) in design.Images)
        {
            var png = Read(path, Math.Min(remaining, 16 << 20));
            if (Native.Digest(png) != hash) throw new InvalidDataException("案例图片校验失败。" + path);
            assets.Add(hash, png);
            remaining -= png.Length;
        }
        var opened = d with
        {
            Assets = assets,
            Source = $"改编自《{d.Title}》 · {d.Author} · {d.Id}" + (string.IsNullOrWhiteSpace(d.Source) ? "" : " · " + d.Source),
            Layers = d.Layers.Select((layer, i) => layer with { Mirrored = design.Mirrors[i] }).ToArray(),
            Style = d.Style with { Rows = design.Rows, Elements = design.Elements, ColumnGap = design.ColumnGap,
                CardRadius = design.CardRadius, RowHeight = design.RowHeight, ChipHeight = design.ChipHeight, ChipRadius = design.ChipRadius }
        };
        Native.Validate(opened);
        return opened;
    }
}
