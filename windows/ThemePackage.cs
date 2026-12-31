using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NovaStudio;

// Only retain supported declarative fields. Never unpack files into the user's directory.
internal sealed record PluginOrigin(string Id, string Hash, string Version,
    string[] ManifestLines)
{
    public string Description { get; init; } = "";
    public bool? HasImages { get; init; }
    public PluginOrigin Copy() => this with { Id = "", Hash = "", Version = "1.0.1" };
}

internal static class ThemePackage
{
    private static readonly UTF8Encoding Utf8 = new(false, true);
    private const int MiB = 1024 * 1024;
    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Require(bool valid, string message = "皮肤插件格式有误。")
    {
        if (!valid) throw new InvalidDataException(message);
    }

    private static void CheckPath(string path) =>
        Require(Path.GetExtension(path).Equals(".novaplugin", StringComparison.OrdinalIgnoreCase),
                "请选择 .novaplugin 主题插件。");

    private static Dictionary<string, byte[]> ReadFiles(string path, out string hash)
    {
        using var source = File.OpenRead(path);
        return ReadFiles(source, out hash);
    }

    private static Dictionary<string, byte[]> ReadFiles(Stream source, out string hash)
    {
        Require(source.Length is > 0 and <= 12 * MiB, "插件为空或超过 12 MiB。");
        hash = Convert.ToHexStringLower(SHA256.HashData(source));
        source.Position = 0;
        using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
        Require(zip.Entries.Count is > 0 and <= 128, "插件文件数量超限。");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long remaining = 12 * MiB;
        foreach (var entry in zip.Entries)
        {
            string name = entry.FullName;
            Require(Regex.IsMatch(name, @"\A[A-Za-z0-9][A-Za-z0-9._-]{0,127}\z") && names.Add(name),
                    "插件内有重复文件或无效路径。");
            int limit = name switch
            {
                "theme.yaml" => 65536,
                "skin.yaml" => 16384,
                "typography.yaml" => throw new InvalidDataException("此皮肤含有旧版排版文件 typography.yaml，请用已发布的 Beta.8 工坊另存为外观 v1。"),
                "manifest.yaml" => 65536,
                "README.md" => PluginReadme.Limit,
                "preview.png" => 2 * MiB,
                "stage.novafx" => StageEffect.Limit,
                "motion.novafx" or "focus.novafx" => SkinEffect.Limit,
                _ => name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ? 8 * MiB : 0
            };
            Require(entry.Length > 0 && entry.Length <= limit && entry.Length <= remaining,
                    $"插件包含不支持的文件或大小超限。{name}");
            remaining -= entry.Length;
            using var stream = entry.Open();
            byte[] data = new byte[entry.Length];
            stream.ReadExactly(data);
            Require(stream.ReadByte() < 0);
            files.Add(name, data);
        }
        return files;
    }

    // Nova's v1 theme and manifest use flat fields and one level of indentation.
    private sealed class Fields
    {
        public readonly Dictionary<string, string> Values = new(StringComparer.Ordinal);
        public readonly Dictionary<string, string> Raw = new(StringComparer.Ordinal);
        public readonly List<Fields> Layers = [];

        private void Add(string line, string prefix)
        {
            int index = line.IndexOf(':');
            Require(index > 0);
            string key = prefix + line[..index].Trim();
            string value = line[(index + 1)..].Trim();
            Require(value.Length > 0 && Raw.TryAdd(key, value), $"插件字段为空或重复。{key}");
            if (value[0] is '\'' or '"')
            {
                Require(value.Length >= 2 && value[^1] == value[0]);
                value = value[1..^1];
            }
            Values.Add(key, value);
        }

        public Fields() { }

        // Both declarations are inline maps. Commas in slice/padding tuples
        // separate coordinates, not fields. This format has no nested maps.
        public static Fields Map(string raw)
        {
            Require(raw.StartsWith('{') && raw.EndsWith('}'), "部件或装饰需要单行映射。");
            var result = new Fields();
            bool inList = false;
            int start = 1;
            for (int i = 1; i < raw.Length - 1; i++)
            {
                switch (raw[i])
                {
                    case '{' or '}': throw new InvalidDataException("部件或装饰不允许嵌套映射。");
                    case '[': Require(!inList); inList = true; break;
                    case ']': Require(inList); inList = false; break;
                    case ',' when !inList:
                        result.Add(raw[start..i], "");
                        start = i + 1;
                        break;
                }
            }
            Require(!inList);
            result.Add(raw[start..^1], "");
            return result;
        }

        public Fields(byte[] bytes)
        {
            string group = "";
            var sections = new HashSet<string>();
            foreach (string input in Utf8.GetString(bytes).TrimStart('\uFEFF').Replace("\r", "").Split('\n'))
            {
                string line = input.TrimEnd();
                char quote = '\0';
                for (int i = 0; i < line.Length; ++i)
                {
                    if (quote != '\0') { if (line[i] == quote) quote = '\0'; }
                    else if (line[i] is '\'' or '"') quote = line[i];
                    else if (line[i] == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1])))
                    {
                        line = line[..i].TrimEnd();
                        break;
                    }
                }
                if (line.Length == 0 || line.TrimStart().StartsWith('#')) continue;
                Require(!line.Any(char.IsControl));
                if (!line.StartsWith(' '))
                {
                    group = "";
                    if (line.EndsWith(':'))
                    {
                        group = line[..^1];
                        Require(sections.Add(group) && group is "files" or "layout" or "style" or "shape" or "font" or "colors" or "decorations");
                    }
                    else if (line.StartsWith("decorations:") && line["decorations:".Length..].Trim() == "[]")
                        Require(sections.Add("decorations"), "重复定义装饰列表。");
                    else Add(line, "");
                }
                else
                {
                    Require(group.Length > 0 && line.StartsWith("  ") && !line.StartsWith("   "));
                    if (group == "decorations")
                    {
                        Require(line.StartsWith("  - {") && line.EndsWith('}') && Layers.Count < 16);
                        Layers.Add(Map(line[4..]));
                    }
                    else Add(line[2..], group + "/");
                }
            }
        }

        public string Get(string key, string? fallback = null) =>
            Values.GetValueOrDefault(key) ?? fallback ?? throw new InvalidDataException($"插件缺少字段 {key}。");

        public int Int(string key, int min, int max, int fallback)
        {
            if (!Values.ContainsKey(key)) return fallback;
            Require(int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) &&
                    n >= min && n <= max, $"数值超出范围。{key}");
            return n;
        }

        public double Number(string key, double min, double max, double fallback)
        {
            if (!Values.ContainsKey(key)) return fallback;
            Require(double.TryParse(Get(key), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) &&
                    n >= min && n <= max, $"数值超出范围。{key}");
            return n;
        }

        public void Alias(string old, string key)
        {
            if (Values.Remove(old, out var value))
                Require(Values.TryAdd(key, value), $"新旧字段重复。{key}");
        }

        public int[] Four(string key, int max)
        {
            var raw = Get(key);
            Require(raw.StartsWith('[') && raw.EndsWith(']'));
            var items = raw[1..^1].Split(',');
            Require(items.Length == 4);
            return items.Select(item =>
            {
                Require(int.TryParse(item, out int n) && n >= 0 && n <= max);
                return n;
            }).ToArray();
        }

        public string[] Preserve(params string[] keys) =>
            keys.Where(Raw.ContainsKey).Select(k => $"{k}: {Raw[k]}").ToArray();
    }

    public static Document Open(string path, bool forMarket = false)
    {
        CheckPath(path);
        using var source = File.OpenRead(path);
        return Open(source, forMarket);
    }

    internal static Document OpenExample(byte[] bytes)
    {
        using var source = new MemoryStream(bytes, writable: false);
        var example = Open(source, false);
        return example with { Id = Guid.NewGuid().ToString("N"), Revision = 1, Origin = null };
    }

    private static Document Open(Stream source, bool forMarket)
    {
        try
        {
            var files = ReadFiles(source, out var hash);
            var meta = new Fields(files["manifest.yaml"]);
            Require(meta.Get("type") == "theme" && meta.Get("api_version") == "1",
                    "仅支持 API 1 的主题插件。");
            Require(meta.Values.Keys.Count(k => k.StartsWith("files/")) == files.Count - 1);
            foreach (var (name, bytes) in files)
                if (name != "manifest.yaml")
                    Require(meta.Get("files/" + name) == Digest(bytes), $"文件校验失败。{name}");
            string id = meta.Get("id");
            Require(Regex.IsMatch(id, @"\A[a-z0-9_-]{1,64}\z"));
            var version = meta.Get("version");
            ulong revision = PluginVersion.Revision(version);
            if (forMarket)
            {
                Require(files.TryGetValue("README.md", out var readme), "请在包内附上 README.md。");
                Require(PluginReadme.Error(Utf8.GetString(readme!), out _) == null, "请检查 README.md 的内容和大小。");
                Require(!string.IsNullOrWhiteSpace(meta.Get("description", "")), "请填写投稿简介。");
                Require(meta.Get("min_nova", "") == Editor.NovaCore, $"市场要求最低版本为 {Editor.NovaCore}，请核对原包。");
                Require(!files.Keys.Any(name => Regex.IsMatch(name, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])\.",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)), "包内含 Windows 保留文件名。");
            }
            Require(meta.Layers.Count == 0);
            if (meta.Values.ContainsKey("min_nova"))
                Require(Version.TryParse(meta.Get("min_nova"), out var minimum) && minimum.Build >= 0, "最低版本号无效。");
            var theme = new Fields(files["theme.yaml"]);
            Require(theme.Get("version", "1") == "1");
            // Beta.8 recognizes these aliases, including in externally converted themes.
            foreach (var key in new[] { "edge", "column_gap", "row_height", "chip_height" })
                theme.Alias("shape/" + key, "layout/" + key);
            foreach (var key in new[] { "card_radius", "chip_radius", "chip_padding", "selected_char", "preview_alt" })
                theme.Alias("shape/" + key, "style/" + key);
            var colors = theme.Values.Where(k => k.Key.StartsWith("colors/") && k.Value.Length != 0)
                .ToDictionary(k => k.Key[7..], k => k.Value, StringComparer.Ordinal);
            Require(theme.Values.Keys.Where(k => k.StartsWith("colors/")).Select(k => k[7..]).All(k => k is "blue" or "purple" or "orange" or "green" or "chip_text" or
                "focus" or "focus_text" or "alt_fill" or "alt_hover" or "card" or "text" or "dim" or
                "share" or "branch" or "preedit" or "divider" or "connector" or "chip_border" or "card_border"), "主题包含无法编辑的颜色。");
            Require(theme.Layers.Count == 0 && theme.Values.Keys.All(k => k is "name" or "version" or "author" or
                "appearance" or "font/face" or "font/mono" or "font/latin" or "font/size" or "font/preedit_size" or
                "font/preedit_face" or
                "layout/edge" or "layout/column_gap" or "layout/row_height" or "layout/chip_height" or
                "layout/backdrop" or "layout/preedit_position" or "layout/preedit_gap" or "layout/mode" or
                "layout/candidate_direction" or "layout/item_gap" or "style/candidate_container" or
                "style/highlight" or "style/label_format" or "style/chip_border" or "style/chip_fill" or
                "style/card_border" or "style/card_radius" or "style/chip_radius" or "style/chip_padding" or
                "style/connector" or "style/branch" or "style/divider" or "style/syllable_separator" or
                "style/selected_char" or "style/preview_alt" || k.StartsWith("colors/")), "主题中含有暂不支持的字段。");
            var panel = new PanelOptions(
                theme.Get("layout/mode", "segmented"), theme.Get("layout/candidate_direction", "vertical"),
                theme.Values.ContainsKey("layout/item_gap") ? theme.Int("layout/item_gap", 0, 24, 3) : null,
                theme.Get("style/candidate_container", "pills"), theme.Get("style/highlight", "fill"),
                theme.Get("style/label_format", "plain"), theme.Number("style/chip_border", 0, 4, 0),
                theme.Get("style/chip_fill", "solid"), theme.Number("style/card_border", 0, 4, 0));
            ThemeFont? font = null;
            if (theme.Values.Keys.Any(k => k is "font/face" or "font/mono" or "font/latin" or "font/size" or "font/preedit_face"))
            {
                string mono = theme.Get("font/mono", "");
                font = new(theme.Get("font/face", ""), mono, theme.Number("font/size", 10, 40, 15),
                    theme.Get("font/latin", "")) { PreeditFace = theme.Get("font/preedit_face", "") };
            }
            var position = theme.Get("layout/preedit_position", "auto");
            Require(position is "auto" or "top", "编码行位置无效。");
            var rows = new InputRows(theme.Number("font/preedit_size", 0, 40, 0),
                theme.Number("layout/preedit_gap", 0, 64, 6), position == "top");
            // An absent setting has the same value as in a new theme. Explicit older choices still win.
            var defaults = new StyleData();
            var doc = new Document
            {
                Id = id, Revision = revision, Title = meta.Get("name"),
                Author = meta.Get("author", ""), Source = meta.Get("source", ""),
                License = meta.Get("license", ""),
                Style = new()
                {
                    Appearance = theme.Get("appearance", meta.Get("appearance", "dark")),
                    Edge = theme.Int("layout/edge", 2, 30, defaults.Edge),
                    ChipPadding = theme.Int("style/chip_padding", 2, 24, defaults.ChipPadding),
                    ColumnGap = theme.Number("layout/column_gap", 0, 40, defaults.ColumnGap),
                    CardRadius = theme.Number("style/card_radius", 0, 24, defaults.CardRadius),
                    RowHeight = theme.Number("layout/row_height", 1.1, 2.5, defaults.RowHeight),
                    ChipHeight = theme.Number("layout/chip_height", 1.1, 2.5, defaults.ChipHeight),
                    ChipRadius = theme.Number("style/chip_radius", 0, 16, defaults.ChipRadius),
                    Elements = new(theme.Get("layout/backdrop", defaults.Elements.Backdrop),
                        theme.Get("style/connector", defaults.Elements.Connector), theme.Get("style/branch", defaults.Elements.Branch),
                        theme.Get("style/divider", defaults.Elements.Divider), theme.Get("style/syllable_separator", defaults.Elements.Separator),
                        theme.Get("style/selected_char", defaults.Elements.SelectedChar), theme.Get("style/preview_alt", defaults.Elements.PreviewAlt)),
                    Font = font, Colors = colors, Rows = rows, Panel = panel
                }
            };
            var referenced = new HashSet<string>(StringComparer.Ordinal);
            long pixels = 4194304, compressed = 8 * MiB;
            var sizes = new Dictionary<string, (int W, int H)>();
            (string Digest, int Width, int Height) Picture(string name)
            {
                Require(name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && name != "preview.png");
                referenced.Add(name);
                var data = files[name];
                string key = Digest(data);
                if (!sizes.TryGetValue(name, out var size))
                {
                    Require((compressed -= data.Length) >= 0);
                    var image = Native.Pixels(data);
                    size = (image.PixelWidth, image.PixelHeight);
                    Require(size.W <= 2048 && size.H <= 2048 && (pixels -= (long)size.W * size.H) >= 0);
                    doc.Assets.TryAdd(key, data);
                    sizes.Add(name, size);
                }
                return (key, size.W, size.H);
            }
            if (files.TryGetValue("stage.novafx", out var stage)) doc = doc with { Stage = new(stage) };
            if (files.TryGetValue("skin.yaml", out var config))
            {
                var skin = new Fields(config);
                string versionText = skin.Get("version");
                Require(versionText is "1" or "2", "仅支持静态皮肤 v1 和 v2。");
                int skinVersion = versionText == "2" ? 2 : 1;
                Require(!skin.Values.ContainsKey("pinyin") && !skin.Values.ContainsKey("divider"),
                    "此皮肤使用旧版颜色字段。请先用独立转换工具 export_beta8.py 生成兼容副本。");
                Require(skin.Values.Keys.All(k => k is "version" or "layout" or "frame" or "slice" or
                    "padding" or "frame_padding" or "wrap" or "min_width" or "frame_height" ||
                    (skinVersion == 2 && Document.ComponentKeys.Contains(k))), "含有暂不支持的皮肤字段。");
                var parts = new Dictionary<string, ComponentData>(StringComparer.Ordinal);
                foreach (var key in Document.ComponentKeys)
                {
                    if (!skin.Raw.TryGetValue(key, out string? value)) continue;
                    var part = Fields.Map(value);
                    Require(part.Values.Keys.All(k => k is "image" or "slice" or "padding" or "opacity"),
                        $"部件包含未知字段。{key}");
                    var (asset, width, height) = Picture(part.Get("image"));
                    var cuts = part.Four("slice", 2048);
                    Require(cuts[0] + cuts[2] < width && cuts[1] + cuts[3] < height,
                        $"部件的九宫格切线必须保留中心区域。{key}");
                    parts.Add(key, new(asset, cuts,
                        part.Values.ContainsKey("padding") ? part.Four("padding", 256) : new int[4],
                        part.Int("opacity", 0, 100, 100)));
                }
                bool hasFrame = skin.Values.ContainsKey("frame");
                Require(hasFrame == skin.Values.ContainsKey("slice"), "外框图和切线需要同时指定。");
                Require(hasFrame || parts.Count > 0, "静态皮肤需要外框或部件贴图。");
                skin.Alias("padding", "frame_padding");
                Require(!skin.Values.ContainsKey("wrap") || !skin.Values.ContainsKey("layout"), "重复定义包围范围。");
                string layout = skin.Get("wrap", "panel") switch
                {
                    "panel" => skin.Get("layout", "classic"), "main_row" => "layered",
                    _ => throw new InvalidDataException("包围范围无效。")
                };
                int[] padding = skin.Values.ContainsKey("frame_padding") ? skin.Four("frame_padding", 256) : [0, 0, 0, 0];
                var layers = new List<LayerData>();
                foreach (var l in skin.Layers)
                {
                    Require(l.Values.Keys.All(k => k is "image" or "side" or "mode" or "width" or "x" or
                        "y" or "spacing" or "count" or "opacity" or "layer" or "avoid"), "含有暂不支持的装饰字段。");
                    int number = layers.Count + 1;
                    if (doc.Stage?.Operations.Any(op => op.Layer == number) == true)
                        Require(l.Get("image") == $"layer-{number}.png",
                            $"上沿动效需要第 {number} 个装饰对应 layer-{number}.png，请检查编号或重复素材。");
                    var (image, width, height) = Picture(l.Get("image"));
                    var align = l.Get("mode", "center");
                    var side = l.Get("side");
                    Require(align is "start" or "center" or "end" ||
                        (side is "top" or "bottom" && align is "repeat" or "space-between" or "stretch"),
                        $"装饰排列方式与锚定边不匹配。{side} / {align}");
                    int display = l.Int("width", 1, 512, width);
                    double scale = (double)display / width;
                    if (scale * width > display) scale = Math.BitDecrement(scale);
                    Require(display <= 512 && scale * height <= 512);
                    layers.Add(new LayerData
                    {
                        Asset = image, OriginalWidth = display, Plane = l.Get("layer", "foreground"), Side = side, Align = align,
                        Spacing = l.Int("spacing", 4, 2048, 64), Count = l.Int("count", 2, 64, 3),
                        X = l.Int("x", -512, 512, 0), Y = l.Int("y", -512, 512, 0),
                        Avoid = l.Get("avoid", "none"), Scale = scale, Opacity = l.Int("opacity", 0, 100, 100) / 100.0
                    });
                }
                var frame = new FrameData
                {
                    Padding = padding, Layout = layout,
                    MinWidth = skin.Int("min_width", 0, 2048, 0), Height = skin.Int("frame_height", 0, 2048, 0)
                };
                if (hasFrame)
                {
                    var (asset, w, h) = Picture(skin.Get("frame"));
                    frame = frame with { Asset = asset, Corner = [0, 0, w, h], Slice = skin.Four("slice", 2048) };
                }
                doc = doc with
                {
                    SkinVersion = skinVersion, Components = parts,
                    Frame = hasFrame ? frame : null, Frameless = hasFrame ? null : frame, Layers = layers.ToArray()
                };
            }
            Require(files.Keys.All(k => !k.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                k == "preview.png" || referenced.Contains(k)), "插件含有未引用的图片。");
            if (files.TryGetValue("preview.png", out var preview))
            {
                var bitmap = Native.Pixels(preview);
                Require(bitmap.PixelWidth <= 2048 && bitmap.PixelHeight <= 2048 &&
                        (long)bitmap.PixelWidth * bitmap.PixelHeight <= 2097152, "预览图超出尺寸限制。");
            }
            if (files.TryGetValue("motion.novafx", out var motion)) doc = doc with { Motion = new(motion) };
            if (files.TryGetValue("focus.novafx", out var focus)) doc = doc with { FocusDecoration = new(focus, true) };
            doc.Stage?.Validate(doc, packaged: true);
            if (forMarket) Require(!doc.UsesV2 && !doc.HasEffects,
                "新版外观和动效请通过本地 .novaplugin 分享，暂不支持市场投稿。");
            Native.Validate(doc);
            if ((doc.Frame ?? doc.Frameless) is FrameData geometry && doc.Layers.Any(l => l.Avoid != "none"))
            {
                // On reopen, distinguish the calculated edges from larger manual insets.
                int[] required = Clearance.Required(doc, key => Native.Pixels(doc.Assets[key]));
                int[] manual = geometry.Padding.Zip(required, (saved, auto) => saved == auto ? 0 : saved).ToArray();
                doc = doc.Frame != null
                    ? doc with { Frame = geometry with { Padding = manual } }
                    : doc with { Frameless = geometry with { Padding = manual } };
            }
            if (files.TryGetValue("README.md", out var bytesReadme))
            {
                string text = Utf8.GetString(bytesReadme);
                if (text != PluginReadme.Automatic(doc))
                    doc = doc with { Readme = text };
            }
            return doc with { Origin = new(id, hash, version, meta.Preserve("description", "min_nova"))
                { HasImages = doc.HasImages, Description = meta.Get("description", "") } };
        }
        catch (Exception e) when (e is KeyNotFoundException or EndOfStreamException or DecoderFallbackException or NotSupportedException)
        {
            throw new InvalidDataException("无法读取主题插件，请检查清单、素材或压缩格式。", e);
        }
    }

    private static void PreserveFields(string path, Document doc, bool images, ExportMetadata? metadata)
    {
        var origin = doc.Origin;
        if (origin == null && doc.Readme == null && !doc.HasEffects && !doc.UsesV2 && metadata == null) return;
        var files = ReadFiles(path, out _);
        if (doc.HasEffects || doc.UsesV2)
        {
            if (doc.Motion != null) files["motion.novafx"] = doc.Motion.Data;
            if (doc.FocusDecoration != null) files["focus.novafx"] = doc.FocusDecoration.Data;
            if (doc.Stage != null) files["stage.novafx"] = doc.Stage.Data;
            var visible = images ? doc : doc with
            {
                Frame = null, Frameless = null, Components = [], SkinVersion = 1, Layers = [], Assets = []
            };
            files["preview.png"] = Preview.Poster(visible);
            files["README.md"] = Utf8.GetBytes(PluginReadme.Automatic(visible));
        }
        if (doc.Readme != null) files["README.md"] = Utf8.GetBytes(doc.Readme);
        var meta = Utf8.GetString(files["manifest.yaml"]);
        var head = meta[..meta.IndexOf("\nfiles:\n", StringComparison.Ordinal)].Split('\n');
        // Keep updates on the same plugin, but let the exporter identify the other variant.
        bool same = origin is { Id.Length: > 0 } && (origin.HasImages == null || origin.HasImages == images);
        for (int i = 0; i < head.Length; i++)
        {
            if (same && head[i].StartsWith("id: ")) head[i] = "id: " + origin!.Id;
            if (head[i].StartsWith("version: ") && (metadata != null || same))
                head[i] = "version: " + (metadata?.Version ?? origin!.Version);
        }
        var preserved = origin?.ManifestLines ?? [];
        var prior = preserved.FirstOrDefault(line => line.StartsWith("min_nova: "));
        int minimum = Array.FindIndex(head, line => line.StartsWith("min_nova: "));
        if (prior != null && minimum >= 0)
        {
            static Version Parse(string value) => Version.Parse(value[10..].Trim().Trim('"', '\''));
            if (Parse(prior) > Parse(head[minimum])) head[minimum] = prior;
        }
        var output = new StringBuilder();
        foreach (var line in head) output.Append(line).Append('\n');
        var description = metadata == null ? preserved.FirstOrDefault(s => s.StartsWith("description: ")) : metadata.DescriptionLine;
        if (description != null) output.Append(description).Append('\n');
        output.Append("files:\n");
        foreach (var (name, bytes) in files)
            if (name != "manifest.yaml") output.Append($"  {name}: {Digest(bytes)}\n");
        files["manifest.yaml"] = Utf8.GetBytes(output.ToString());
        using var stream = new FileStream(path, FileMode.Truncate, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, bytes) in files)
        {
            var member = zip.CreateEntry(name);
            // Reviewed exports must reproduce the creator's digest on the worker.
            if (metadata != null) member.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
            using var entry = member.Open();
            entry.Write(bytes);
        }
    }

    public static PluginOrigin Write(Document doc, string path, bool images, bool creditSource, bool save, ExportMetadata? metadata = null)
    {
        CheckPath(path);
        if (metadata != null) PluginVersion.Revision(metadata.Version);
        if (doc.Readme != null && PluginReadme.Error(doc.Readme, out _) is string error)
            throw new InvalidDataException(error);
        if (images) doc = Clearance.ForExport(doc);
        Require(images || doc.Stage == null, "上沿动效需要静态框体。请导出带图片的版本，或先移除上沿动效。");
        doc.Stage?.Validate(doc, packaged: true);
        if (save && doc.Layers.Any(l => l.Opacity == 0))
            throw new InvalidDataException("完全透明的图层不会出现在成品里。请先移除它或调整透明度，也可以直接导出可见图层。");
        if (save && !images && doc.Layers.Length > 0)
            throw new InvalidDataException("请先为装饰添加框体或部件贴图，或选择仅导出基础主题。");
        string full = Path.GetFullPath(path);
        string temp = Path.Combine(Path.GetDirectoryName(full)!, $".studio-{Guid.NewGuid():N}.novaplugin");
        bool exists = File.Exists(full);
        Require(!exists || (save && doc.Origin?.Hash is { Length: > 0 }), "请选择新的插件文件名。");
        try
        {
            Native.RenderPlugin(doc, temp, images, creditSource, save);
            PreserveFields(temp, creditSource ? doc : doc with { Source = "" }, images, metadata);
            var check = Open(temp);
            Require(check.FocusDecoration?.Hash == doc.FocusDecoration?.Hash, "保存后候选框装饰与原始文件不一致。");
            Require(check.Motion?.Hash == doc.Motion?.Hash, "保存后动效与原始文件不一致。");
            Require(check.Stage?.Hash == doc.Stage?.Hash, "保存后上沿动效与原始文件不一致。");
            if (metadata != null)
                Require(check.Origin!.Version == metadata.Version && check.Origin.Description == metadata.Description,
                        "写入后插件版本或简介不一致。");
            if (doc.Readme != null)
                Require((check.Readme ?? PluginReadme.Automatic(check)) == doc.Readme, "写入后 README.md 内容不一致。");
            Require(check.Title == doc.Title && check.Style.Font == doc.Style.Font &&
                    check.Style.Rows == doc.Style.Rows && check.Style.Elements == doc.Style.Elements &&
                    check.Style.Panel == doc.Style.Panel && check.HasImages == images &&
                    check.Style.Colors.Count == doc.Style.Colors.Count &&
                    doc.Style.Colors.All(c => check.Style.Colors.GetValueOrDefault(c.Key) == c.Value),
                    "写入后主题参数或配色与原稿不一致。");
            if (images)
            {
                Require(check.UsesSkinV2 == doc.UsesSkinV2 && (check.Frame != null) == (doc.Frame != null) &&
                        check.Components.Count == doc.Components.Count, "写入后静态皮肤内容不一致。");
                foreach (var (key, part) in doc.Components)
                    Require(check.Components.TryGetValue(key, out var other) &&
                            part.Asset == other.Asset && part.Opacity == other.Opacity &&
                            part.Slice.SequenceEqual(other.Slice) && part.Padding.SequenceEqual(other.Padding),
                            $"部件写入后校验失败。{key}");
            }
            if (save) Require(check.Layers.Select(l => l.Avoid).SequenceEqual(doc.Layers.Select(l => l.Avoid)),
                "图层避让设置或可见状态发生变化，请检查透明度。");
            if (save) Require(check.Layers.Zip(doc.Layers).All(pair =>
                (pair.First.Side, pair.First.Align, pair.First.Spacing, pair.First.Count) ==
                (pair.Second.Side, pair.Second.Align, pair.Second.Spacing, pair.Second.Count)),
                "保存后装饰排列方式有变化，请检查锚定边和间距。");
            if (save) Require(check.Layers.Length == doc.Layers.Length, "有不可见的图层无法保存，请调整透明度或导出可见图层。");
            if (exists) Require(Open(full).Origin?.Hash == doc.Origin!.Hash, "磁盘上的插件已改动，请另存为独立副本。");
            File.Move(temp, full, exists);
            return check.Origin!;
        }
        catch (IOException ex)
        {
            throw new InvalidDataException("保存插件失败，请检查文件名和目录写入权限。", ex);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
