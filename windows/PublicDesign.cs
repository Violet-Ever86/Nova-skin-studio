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
        if (edited.UsesV2 || product.UsesV2)
            throw new InvalidDataException("当前社区工程格式不能完整保存新版面板或贴图。请用本地 .novaplugin 分享。");
        if (edited.HasEffects || product.HasEffects)
            throw new InvalidDataException("当前社区设计格式尚不支持动效或候选框装饰，请直接分享本地 .novaplugin 成品。");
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
        if (d.Parent is { } parent && (!Gallery.Id(parent.Id) || !Gallery.Hash(parent.Revision) || parent.Id == d.Id))
            throw new InvalidDataException("案例父本标识无效。");
        PluginVersion.Revision(design.Version);
        foreach (var (hash, path) in design.Images)
            if (!new GalleryFile(path, hash).Valid() || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                !(path.StartsWith("materials/", StringComparison.Ordinal) || path == name[..^"design.json".Length] + "assets/" + hash + ".png"))
                throw new InvalidDataException("案例图片路径无效。");
        return design;
    }

    internal static (DirectoryInfo Root, string Relative) Location(string file)
    {
        var folder = Directory.GetParent(Path.GetFullPath(file))!;
        if (!IsDesign(file) || folder.Parent?.Name != "examples" || folder.Parent.Parent is not { } root)
            throw new InvalidDataException("请从主题的 examples 子目录打开 design.json。");
        return (root, "examples/" + folder.Name + "/design.json");
    }

    internal static Document Open(string file, bool forReview = false)
    {
        var (root, name) = Location(file);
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
        var bytes = Read(name, 4 << 20);
        var doc = Parse(bytes, name).Restore(Read, forReview);
        if (forReview) return doc;
        var hash = Native.Digest(bytes);
        return WithLocalVariant(root, hash, doc) with { Parent = new(doc.Id, hash) };
    }

    // A private editable package belongs to one exact public revision. Its path is
    // never supplied by the design, and its identity must not replace the original.
    private static Document WithLocalVariant(DirectoryInfo root, string hash, Document doc)
    {
        static bool Present(string path, bool directory)
        {
            FileAttributes flags;
            try { flags = File.GetAttributes(path); }
            catch (FileNotFoundException) { return false; }
            catch (DirectoryNotFoundException) { return false; }
            if (flags.HasFlag(FileAttributes.ReparsePoint) || flags.HasFlag(FileAttributes.Directory) != directory)
                throw new InvalidDataException("本地动效关联不接受链接或错误的文件类型。" + path);
            return true;
        }

        var home = Path.Combine(root.FullName, ".nova");
        var folder = Path.Combine(home, "variants");
        if (!Present(home, true) || !Present(folder, true)) return doc;
        var plugin = Path.Combine(folder, hash + ".novaplugin");
        var checksum = Path.Combine(folder, hash + ".sha256");
        bool hasPlugin = Present(plugin, false), hasChecksum = Present(checksum, false);
        if (!hasPlugin && !hasChecksum) return doc;
        if (!hasPlugin || !hasChecksum)
            throw new InvalidDataException("本地动效关联不完整，缺少 " + (hasPlugin ? checksum : plugin));

        using var stream = File.OpenRead(checksum);
        if (stream.Length is < 64 or > 128) throw new InvalidDataException("本地动效包摘要格式无效。");
        using var reader = new StreamReader(stream);
        var expected = reader.ReadToEnd().Trim().ToLowerInvariant();
        if (!Gallery.Hash(expected)) throw new InvalidDataException("本地动效包摘要格式无效。");
        Document variant;
        try { variant = Native.Open(plugin); }
        catch (InvalidDataException e)
        {
            throw new InvalidDataException("本地动效包无法打开。" + e.Message, e);
        }
        if (variant.Origin?.Hash != expected) throw new InvalidDataException("本地动效包摘要校验失败。");
        if (variant.Origin.Id != doc.Id) throw new InvalidDataException("本地动效包与公开案例的作品 ID 不一致。");
        if (!variant.HasEffects) throw new InvalidDataException("本地动效包不含动效。");
        return variant with
        {
            Id = doc.Id, Revision = doc.Revision, Origin = null, Title = doc.Title,
            Author = doc.Author, Source = doc.Source, License = doc.License
        };
    }

    internal Document Restore(Func<string, int, byte[]> read, bool forReview)
    {
        var d = Doc;
        var assets = new Dictionary<string, byte[]>();
        int remaining = 192 << 20;
        foreach (var (hash, path) in Images)
        {
            var png = read(path, Math.Min(remaining, 16 << 20));
            if (Native.Digest(png) != hash) throw new InvalidDataException("案例图片校验失败。" + path);
            assets.Add(hash, png);
            remaining -= png.Length;
        }
        var opened = d with
        {
            Assets = assets,
            Source = forReview ? d.Source : $"改编自《{d.Title}》 · {d.Author} · {d.Id}" + (string.IsNullOrWhiteSpace(d.Source) ? "" : " · " + d.Source),
            Layers = d.Layers.Select((layer, i) => layer with { Mirrored = Mirrors[i] }).ToArray(),
            Style = d.Style with { Rows = Rows, Elements = Elements, ColumnGap = ColumnGap,
                CardRadius = CardRadius, RowHeight = RowHeight, ChipHeight = ChipHeight, ChipRadius = ChipRadius }
        };
        Native.Validate(opened);
        return opened;
    }
}
