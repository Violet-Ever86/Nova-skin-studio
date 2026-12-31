using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NovaStudio;

// Public designs share only visible content. Neither draft state nor local filenames are serialized.
internal sealed record PublicDesign(int Schema, string Version, Document Doc, InputRows Rows, Elements Elements,
    double ColumnGap, double CardRadius, double RowHeight, double ChipHeight, double ChipRadius,
    bool[] Mirrors, Dictionary<string, string> Images)
{
    // The design schema is separate from both the catalog and the native document versions.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, GalleryFile>? Effects { get; init; }
    [JsonIgnore] public string Kind => Effects != null ? "motion" : Doc.HasImages ? "static" : "basic";

    internal IEnumerable<GalleryFile> Resources()
    {
        foreach (var (hash, path) in Images) yield return new(path, hash);
        if (Effects != null)
            foreach (var file in Effects.Values) yield return file;
    }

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
        // Only share the attachments actually saved in the product. A newer draft may be private.
        if (edited.Motion?.Hash != product.Motion?.Hash || edited.FocusDecoration?.Hash != product.FocusDecoration?.Hash ||
            edited.Stage?.Hash != product.Stage?.Hash)
            throw new InvalidDataException("动效已更改，请更新成品后再投稿。");
        Dictionary<string, GalleryFile>? effects = null;
        void Attach(string role, byte[]? bytes)
        {
            if (bytes == null) return;
            string path = prefix + "effects/" + role + ".novafx";
            write(path, bytes);
            (effects ??= []).Add(role, new(path, Native.Digest(bytes)));
        }
        Attach("motion", product.Motion?.Data);
        Attach("focus", product.FocusDecoration?.Data);
        Attach("stage", product.Stage?.Data);
        var publicPng = files.Where(f => f.Name.StartsWith("materials/") && f.Name.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
            .GroupBy(f => f.Hash).ToDictionary(g => g.Key, g => g.First().Name);
        var visible = edited.Layers.Where(l => l.Opacity > 0).ToArray();
        bool Available(string hash) => publicPng.ContainsKey(hash) || product.Assets.ContainsKey(hash);
        var frame = edited.Frame is { } original && Available(original.Asset) ? original : product.Frame;
        var layers = visible.Length != product.Layers.Length ? product.Layers :
            visible.Select((layer, i) => Available(layer.Asset) ? layer : product.Layers[i]).ToArray();
        var doc = edited with { Id = product.Origin!.Id, Revision = 1, Frame = frame, Layers = layers,
            Assets = [], Origin = null, Local = new(), Readme = null,
            Motion = null, FocusDecoration = null, Stage = null };
        var images = new Dictionary<string, string>();
        foreach (var hash in doc.References())
        {
            if (!publicPng.TryGetValue(hash, out string? path))
            {
                path = prefix + "assets/" + hash + ".png";
                if (!product.Assets.TryGetValue(hash, out var bytes))
                    throw new InvalidDataException("成品缺少案例引用的贴图，请重新保存成品。");
                write(path, bytes);
            }
            images.Add(hash, path);
        }
        var style = edited.Style;
        int schema = doc.UsesV2 || product.UsesV2 || effects != null ? 2 : 1;
        return new(schema, product.Origin.Version, doc, style.Rows, style.Elements, style.ColumnGap, style.CardRadius,
            style.RowHeight, style.ChipHeight, style.ChipRadius, layers.Select(l => l.Mirrored).ToArray(), images)
            { Effects = effects };
    }

    internal static PublicDesign Parse(byte[] data, string name)
    {
        if (data.Length > 4 << 20 || !name.StartsWith("examples/", StringComparison.Ordinal) ||
            !name.EndsWith("/design.json", StringComparison.Ordinal) || name.Count(c => c == '/') != 2)
            throw new InvalidDataException("案例文件名或大小无效。");
        var design = Gallery.Parse<PublicDesign>(data);
        var d = design.Doc;
        if (design.Schema is not (1 or 2) || d == null || d.SchemaVersion != 1 || !Gallery.Id(d.Id) ||
            string.IsNullOrWhiteSpace(design.Version) || string.IsNullOrWhiteSpace(d.Title) ||
            d.Style?.Colors == null || d.Layers is not { Length: <= 256 } || design.Rows == null ||
            design.Elements == null || design.Mirrors?.Length != d.Layers.Length ||
            design.Images is not { Count: <= 128 } || d.Layers.Any(l => l == null || l.Opacity <= 0) ||
            d.SkinVersion is not (1 or 2) || d.Components.Any(pair =>
                !Document.ComponentKeys.Contains(pair.Key) || pair.Value is not { Slice.Length: 4, Padding.Length: 4 }) ||
            (design.Schema == 1 && (d.UsesSkinV2 || d.Frameless != null || design.Effects != null)) ||
            !d.References().SetEquals(design.Images.Keys))
            throw new InvalidDataException("案例格式无效。");
        if (d.Parent is { } parent && (!Gallery.Id(parent.Id) || !Gallery.Hash(parent.Revision) || parent.Id == d.Id))
            throw new InvalidDataException("案例父本标识无效。");
        PluginVersion.Revision(design.Version);
        foreach (var (hash, path) in design.Images)
            if (!new GalleryFile(path, hash).Valid() || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                !(path.StartsWith("materials/", StringComparison.Ordinal) || path == name[..^"design.json".Length] + "assets/" + hash + ".png"))
                throw new InvalidDataException("案例图片路径无效。");
        if (design.Effects is { } effects)
        {
            if (effects.Count is < 1 or > 3) throw new InvalidDataException("案例动效数量无效。");
            foreach (var (role, file) in effects)
                if (role is not ("motion" or "focus" or "stage") || file?.Valid() != true ||
                    file.Path != name[..^"design.json".Length] + "effects/" + role + ".novafx")
                    throw new InvalidDataException("案例动效类型、路径或摘要无效。");
        }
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
        var design = Parse(bytes, name);
        var doc = design.Restore(Read, forReview);
        if (forReview) return doc;
        var hash = Native.Digest(bytes);
        // Only legacy designs may have a private motion companion. V2 is self-contained.
        if (design.Schema == 1) doc = WithLocalVariant(root, hash, doc);
        return doc with { Parent = new(doc.Id, hash) };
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
        if (Effects != null)
        {
            foreach (var (role, file) in Effects)
            {
                int limit = role == "stage" ? StageEffect.Limit : SkinEffect.Limit;
                var data = read(file.Path, limit);
                if (data.Length == 0 || data.Length > limit || Native.Digest(data) != file.Sha256)
                    throw new InvalidDataException("案例动效校验失败。" + file.Path);
                opened = role switch
                {
                    "motion" => opened with { Motion = new(data) },
                    "focus" => opened with { FocusDecoration = new(data, focus: true) },
                    "stage" => opened with { Stage = new(data) },
                    _ => throw new InvalidDataException("未知的案例动效类型。")
                };
            }
        }
        Native.Validate(opened);
        return opened;
    }
}
