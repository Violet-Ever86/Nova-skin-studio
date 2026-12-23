using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace NovaStudio;

// Only retain supported declarative fields. Never unpack files into the user's directory.
internal sealed record PluginOrigin(string Id, string Hash, string VersionPrefix,
    string[] ThemeLines, string[] SkinLines, string[] ManifestLines)
{
    public PluginOrigin Copy() => this with { Id = "", Hash = "", VersionPrefix = "1.0." };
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
        Require(source.Length is > 0 and <= 12 * MiB, "插件为空或超过 12 MiB。");
        hash = Convert.ToHexStringLower(SHA256.HashData(source));
        source.Position = 0;
        using var zip = new ZipArchive(source, ZipArchiveMode.Read);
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
                "theme.yaml" or "skin.yaml" => 16384,
                "typography.yaml" => 1024,
                "manifest.yaml" => 65536,
                "README.md" => 256 * 1024,
                "preview.png" => 2 * MiB,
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

        public Fields(byte[] bytes)
        {
            string group = "";
            var sections = new HashSet<string>();
            foreach (string input in Utf8.GetString(bytes).TrimStart('\uFEFF').Replace("\r", "").Split('\n'))
            {
                string line = input.TrimEnd();
                if (line.Length == 0 || line.TrimStart().StartsWith('#')) continue;
                Require(!line.Any(char.IsControl));
                if (!line.StartsWith(' '))
                {
                    group = "";
                    if (line.EndsWith(':'))
                    {
                        group = line[..^1];
                        Require(sections.Add(group) && group is "files" or "shape" or "font" or "colors" or "decorations");
                    }
                    else Add(line, "");
                }
                else
                {
                    Require(group.Length > 0 && line.StartsWith("  ") && !line.StartsWith("   "));
                    if (group == "decorations")
                    {
                        Require(line.StartsWith("  - {") && line.EndsWith('}') && Layers.Count < 16);
                        var layer = new Fields();
                        foreach (var pair in line[5..^1].Split(',')) layer.Add(pair, "");
                        Layers.Add(layer);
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

        public double Shape(string key, double min, double max, double fallback) =>
            double.TryParse(Get("shape/" + key, ""), NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
                && double.IsFinite(value) ? Math.Clamp(value, min, max) : fallback;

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

    public static Document Open(string path)
    {
        CheckPath(path);
        try
        {
            var files = ReadFiles(path, out var hash);
            var meta = new Fields(files["manifest.yaml"]);
            Require(meta.Get("type") == "theme" && meta.Get("api_version") == "1",
                    "仅支持 API 1 的主题插件。");
            Require(meta.Values.Keys.Count(k => k.StartsWith("files/")) == files.Count - 1);
            foreach (var (name, bytes) in files)
                if (name != "manifest.yaml")
                    Require(meta.Get("files/" + name) == Digest(bytes), $"文件校验失败。{name}");
            string id = meta.Get("id");
            Require(Regex.IsMatch(id, @"\A[a-z0-9_-]{1,64}\z"));
            if (meta.Values.ContainsKey("min_nova"))
            {
                var target = typeof(ThemePackage).Assembly.GetName().Version!;
                Require(Version.TryParse(meta.Get("min_nova"), out var minimum) && minimum <= target,
                    $"这个插件要求 Nova {meta.Get("min_nova")} 或更高版本，请使用对应的工坊。");
            }
            var version = meta.Get("version");
            Require(Regex.IsMatch(version, @"\A[0-9]+\.[0-9]+\.[0-9]+\z"), "仅支持三段数字版本的主题。");
            int patch = version.LastIndexOf('.') + 1;
            Require(ulong.TryParse(version[patch..], out ulong revision));
            var theme = new Fields(files["theme.yaml"]);
            Require(theme.Get("version", "1") == "1");
            var colors = theme.Values.Where(k => k.Key.StartsWith("colors/"))
                .ToDictionary(k => k.Key[7..], k => k.Value, StringComparer.Ordinal);
            var extra = new List<string>();
            Require(theme.Values.Keys.All(k => k is "name" or "version" or "author" or "appearance" or
                "font/face" or "font/mono" or "font/size" or "shape/card_radius" or "shape/chip_radius" or
                "shape/column_gap" or "shape/row_height" or "shape/chip_height" or "shape/edge" or
                "shape/chip_padding" || k.StartsWith("colors/")), "主题中含有暂不支持的字段。");
            ThemeFont? font = null;
            if (theme.Values.Keys.Any(k => k.StartsWith("font/")))
            {
                Require(double.TryParse(theme.Get("font/size", "15"), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double points) && points is >= 10 and <= 40,
                    "字号应为 10 至 40 磅。");
                font = new(theme.Get("font/face", ""), theme.Get("font/mono", ""), points);
            }
            extra.AddRange(theme.Preserve("shape/card_radius", "shape/chip_radius", "shape/column_gap",
                "shape/row_height", "shape/chip_height").Select(f => "  " + f[6..]));
            var rows = new InputRows();
            if (files.TryGetValue("typography.yaml", out var rowFile))
            {
                var options = new Fields(rowFile);
                Require(options.Get("version") == "1" && options.Layers.Count == 0 &&
                    options.Values.Keys.All(k => k is "version" or "pinyin_size" or "gap" or "fixed" or
                        "x" or "y" or "candidate_dx"), "不支持的拼音定位设置。");
                rows = new(options.Int("pinyin_size", 0, 40, 0), options.Int("gap", 0, 64, 6),
                    options.Int("fixed", 0, 1, 0) == 1, options.Int("x", 0, 512, 0),
                    options.Int("y", 0, 512, 0), options.Int("candidate_dx", -256, 256, 0));
                Require((rows.Size == 0 || rows.Size >= 8) && rows.X + rows.CandidateX >= 0, "拼音字号或候选位置超出范围。");
            }
            var doc = new Document
            {
                Id = id, Revision = Math.Max(1UL, revision), Title = meta.Get("name"),
                Author = meta.Get("author", ""), Source = meta.Get("source", ""),
                License = meta.Get("license", ""),
                Style = new()
                {
                    Appearance = theme.Get("appearance", meta.Get("appearance", "dark")),
                    Edge = theme.Int("shape/edge", 2, 30, 8), ChipPadding = theme.Int("shape/chip_padding", 2, 24, 8),
                    RowHeight = theme.Shape("row_height", 1.1, 2.5, 1.5),
                    ChipHeight = theme.Shape("chip_height", 1.1, 2.5, 1.6),
                    ChipRadius = theme.Shape("chip_radius", 0, 16, 6),
                    Font = font, Colors = colors, Rows = rows
                }
            };
            string[] skinLines = [];
            long pixels = 4194304, compressed = 8 * MiB;
            var sizes = new Dictionary<string, (int W, int H)>();
            (string Digest, int Width, int Height) Picture(string name)
            {
                Require(name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && name != "preview.png");
                var data = files[name];
                string key = Digest(data);
                if (!sizes.TryGetValue(key, out var size))
                {
                    Require((compressed -= data.Length) >= 0);
                    var image = Native.Pixels(data);
                    size = (image.PixelWidth, image.PixelHeight);
                    Require(size.W <= 2048 && size.H <= 2048 && (pixels -= (long)size.W * size.H) >= 0);
                    doc.Assets.Add(key, data);
                    sizes.Add(key, size);
                }
                return (key, size.W, size.H);
            }
            if (files.TryGetValue("skin.yaml", out var config))
            {
                var skin = new Fields(config);
                Require(skin.Get("version") == "1", "当前只支持静态皮肤 v1。");
                Require(skin.Values.Keys.All(k => k is "version" or "layout" or "frame" or "slice" or
                    "padding" or "min_width" or "frame_height" or "pinyin" or "divider"), "含有暂不支持的皮肤字段。");
                var (asset, w, h) = Picture(skin.Get("frame"));
                skinLines = skin.Preserve("pinyin", "divider");
                foreach (string key in new[] { "pinyin", "divider" })
                    if (skin.Values.ContainsKey(key)) Require(Regex.IsMatch(skin.Get(key), @"^#[A-Fa-f0-9]{6}([A-Fa-f0-9]{2})?$"));
                var layers = new List<LayerData>();
                foreach (var l in skin.Layers)
                {
                    Require(l.Values.Keys.All(k => k is "image" or "side" or "mode" or "width" or "x" or
                        "y" or "spacing" or "count" or "opacity" or "layer"), "含有暂不支持的装饰字段。");
                    var (image, width, height) = Picture(l.Get("image"));
                    var align = l.Get("mode", "center");
                    Require(align is "start" or "center" or "end", $"暂不支持此装饰排列方式。{align}");
                    int display = l.Int("width", 1, 512, width);
                    double scale = (double)display / width;
                    if (scale * width > display) scale = Math.BitDecrement(scale);
                    Require(display <= 512 && scale * height <= 512);
                    layers.Add(new LayerData
                    {
                        Asset = image, OriginalWidth = display, Plane = l.Get("layer", "foreground"), Side = l.Get("side"), Align = align,
                        X = l.Int("x", -512, 512, 0), Y = l.Int("y", -512, 512, 0),
                        Scale = scale, Opacity = l.Int("opacity", 0, 100, 100) / 100.0
                    });
                }
                doc = doc with
                {
                    Frame = new FrameData
                    {
                        Asset = asset, Corner = [0, 0, w, h], Slice = skin.Four("slice", 2048),
                        Pinyin = skin.Values.GetValueOrDefault("pinyin"), Divider = skin.Values.GetValueOrDefault("divider"),
                        Padding = skin.Four("padding", 256), Layout = skin.Get("layout", "classic"),
                        MinWidth = skin.Int("min_width", 0, 2048, 0), Height = skin.Int("frame_height", 0, 2048, 0)
                    },
                    Layers = layers.ToArray()
                };
            }
            Native.Validate(doc);
            return doc with { Origin = new(id, hash, version[..patch], extra.ToArray(), skinLines,
                meta.Preserve("description")) };
        }
        catch (Exception e) when (e is KeyNotFoundException or EndOfStreamException or DecoderFallbackException or NotSupportedException)
        {
            throw new InvalidDataException("无法读取主题插件，请检查清单、素材或压缩格式。", e);
        }
    }

    private static void PreserveFields(string path, Document doc)
    {
        var rows = doc.Style.Rows;
        if (doc.Origin == null && rows == new InputRows()) return;
        var origin = doc.Origin ?? new PluginOrigin("", "", "", [], [], []);
        var files = ReadFiles(path, out _);
        if (rows != new InputRows())
            files["typography.yaml"] = Utf8.GetBytes(FormattableString.Invariant(
                $"version: 1\npinyin_size: {rows.Size}\ngap: {rows.Gap}\nfixed: {(rows.Fixed ? 1 : 0)}\nx: {rows.X}\ny: {rows.Y}\ncandidate_dx: {rows.CandidateX}\n"));
        var theme = Utf8.GetString(files["theme.yaml"]);
        var insert = "shape:\n" + string.Join("", origin.ThemeLines.Select(s => s + "\n"));
        files["theme.yaml"] = Utf8.GetBytes(theme.Replace("\nshape:\n", "\n" + insert));
        if (files.TryGetValue("skin.yaml", out var skin))
            files["skin.yaml"] = Utf8.GetBytes(Utf8.GetString(skin).Replace("version: 1\n",
                "version: 1\n" + string.Join("", origin.SkinLines.Select(s => s + "\n"))));
        var meta = Utf8.GetString(files["manifest.yaml"]);
        var head = meta[..meta.IndexOf("\nfiles:\n", StringComparison.Ordinal)].Split('\n');
        if (origin.Id.Length > 0)
        {
            for (int i = 0; i < head.Length; i++)
            {
                if (head[i].StartsWith("id: ")) head[i] = "id: " + origin.Id;
                if (head[i].StartsWith("version: ")) head[i] = $"version: {origin.VersionPrefix}{doc.Revision}";
            }
        }
        var output = new StringBuilder();
        foreach (var line in head.Concat(origin.ManifestLines)) output.Append(line).Append('\n');
        output.Append("files:\n");
        foreach (var (name, bytes) in files)
            if (name != "manifest.yaml") output.Append($"  {name}: {Digest(bytes)}\n");
        files["manifest.yaml"] = Utf8.GetBytes(output.ToString());
        using var stream = new FileStream(path, FileMode.Truncate, FileAccess.Write, FileShare.None);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var (name, bytes) in files)
        {
            using var entry = zip.CreateEntry(name).Open();
            entry.Write(bytes);
        }
    }

    // Only the base theme is supported by the stable Windows client. Drafts
    // keep editor-only layout and artwork so exporting never loses source data.
    internal static void ExportStable(Document doc, string path, bool creditSource)
    {
        var output = doc with
        {
            Frame = null, Layers = [], Assets = new(),
            Style = doc.Style with { Rows = new() },
            Origin = doc.Frame == null ? doc.Origin : doc.Origin?.Copy()
        };
        Write(output, path, false, creditSource, false);
    }

    public static PluginOrigin Write(Document doc, string path, bool images, bool creditSource, bool save)
    {
        CheckPath(path);
        if (save && doc.Layers.Any(l => l.Opacity == 0))
            throw new InvalidDataException("完全透明的图层不会出现在成品里。请先移除它或调整透明度，也可以直接导出可见图层。");
        if (save && !images && doc.Layers.Length > 0)
            throw new InvalidDataException("请先为装饰添加框体，或选择仅导出基础主题。");
        string full = Path.GetFullPath(path);
        string temp = Path.Combine(Path.GetDirectoryName(full)!, $".studio-{Guid.NewGuid():N}.novaplugin");
        bool exists = File.Exists(full);
        Require(!exists || (save && doc.Origin?.Hash is { Length: > 0 }), "请选择新的插件文件名。");
        try
        {
            Native.RenderPlugin(doc, temp, images, creditSource, save);
            PreserveFields(temp, doc);
            var check = Open(temp);
            Require(check.Title == doc.Title && check.Style.Font == doc.Style.Font &&
                    check.Style.Rows == doc.Style.Rows && (check.Frame != null) == images, "写入后校验失败。");
            if (save) Require(check.Layers.Length == doc.Layers.Length, "有不可见的图层无法保存，请调整透明度或导出可见图层。");
            if (exists) Require(Open(full).Origin?.Hash == doc.Origin!.Hash, "磁盘上的插件已改动，请另存为。");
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
