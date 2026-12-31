using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace NovaStudio;

// Only these public fields are reusable. In particular, never import authorization checks.
internal sealed record ThemeCredits(string Title, string Author, string Version, string Description, string Source,
    string License, bool AllowRemix);

internal sealed record SubmissionInfo(string Title, string Author, string Description, string Version, string Source,
    string License, bool Authorized, bool Official, bool AllowRemix, string? Readme = null,
    IReadOnlyDictionary<string, string>? Versions = null, IReadOnlyList<string>? OfficialIds = null)
{
    internal void Validate()
    {
        if (new[] { Title, Author, Description, Version, Source, License }.Any(string.IsNullOrWhiteSpace) ||
            Author == "未署名" || License.Equals("NOASSERTION", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请填写作品名、作者、简介、版本、来源和明确的许可。");
        if (!Authorized) throw new InvalidDataException("请先确认发布授权。");
        PluginVersion.Revision(Version);
        if (Readme != null && PluginReadme.Error(Readme, out _) is { } problem) throw new InvalidDataException(problem);
    }
}

internal sealed record OfficialPlugin(string Id, string Version, string Entry, string Hash, string? Readme, string? Minimum);
internal sealed record SubmissionBundle(string Archive, string Sha256, IReadOnlyList<OfficialPlugin> Official)
{
    internal byte[] Receipt() => JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = 2, communitySha256 = Sha256, authorized = true, official = Official.Count > 0,
        plugins = Official.Select(j => new { j.Id, j.Version, sha256 = j.Hash, j.Readme, j.Minimum })
    }, PublicDesign.Metadata);
}
internal sealed record PublicFile(string Name, string Path, long Length, string Hash)
{
    internal static string Digest(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    internal byte[] Bytes()
    {
        using var input = File.OpenRead(Path);
        if (input.Length != Length) throw new InvalidDataException($"文件长度有变化，请重新预检。{Name}");
        byte[] data = new byte[Length];
        input.ReadExactly(data);
        if (Native.Digest(data) != Hash) throw new InvalidDataException($"文件已修改，请重新预检。{Name}");
        return data;
    }
}

internal sealed class SubmissionPlan
{
    internal string Title { get; private init; } = "";
    private string? project;
    internal string ThemeId => "studio-" + Native.Digest(Encoding.UTF8.GetBytes(project ??
        (ids.Count == 0 ? Title : string.Join("/", ids.Values.Order(StringComparer.Ordinal)))))[..32];
    internal ThemeCredits? Credits { get; private init; }
    internal readonly List<PublicFile> Files = [];
    internal readonly List<PublicFile> Plugins = [];
    internal int Materials => Files.Count(f => f.Name.StartsWith("materials/"));
    internal readonly List<PublicFile> Designs = [];
    private readonly Dictionary<string, byte[]> generated = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, PublicDesign> designs = [];
    internal IEnumerable<string> Entries => Files.Except(Plugins).Select(f => f.Name)
        .Concat(generated.Keys).Concat(designs.Keys).Append("theme.json").Append("README.md");
    private readonly Dictionary<string, string?> drafts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> ids = new(StringComparer.OrdinalIgnoreCase);

    internal IEnumerable<(string Id, string Title, string Version)> Versions =>
        designs.Values.Select(d => (d.Doc.Id, d.Doc.Title, d.Version));

    // Gallery can carry newer skins than the official market. A mixed theme can
    // still nominate its compatible cases without removing any community files.
    internal static bool CanRelay(PublicDesign design) =>
        design.Schema == 1 && !design.Doc.UsesV2 && !design.Doc.HasEffects && design.Effects == null;
    internal IEnumerable<PublicDesign> RelayCases => designs.Values.Where(CanRelay);
    internal int MotionCount => designs.Values.Count(d => d.Kind == "motion");

    private static void CheckPath(string path, bool privateMetadata = false)
    {
        var attributes = File.GetAttributes(path);
        if (attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException($"投稿目录不接受链接或重定向。{path}");
        if (!privateMetadata && (attributes & (FileAttributes.Hidden | FileAttributes.System)) != 0)
            throw new InvalidDataException($"请将隐藏文件或系统文件移出公开投稿目录。{path}");
    }

    private static IEnumerable<string> Walk(string dir)
    {
        if (!Directory.Exists(dir)) yield break;
        CheckPath(dir);
        foreach (string file in Directory.EnumerateFileSystemEntries(dir).Order(StringComparer.OrdinalIgnoreCase))
        {
            CheckPath(file);
            if (Directory.Exists(file))
            {
                foreach (string child in Walk(file)) yield return child;
            }
            else yield return file;
        }
    }

    private static void Image(string path)
    {
        try
        {
            if (new FileInfo(path).Length is <= 0 or > 64 * 1024 * 1024)
                throw new InvalidDataException($"图片为空或超过 64 MiB。{path}");
            using var input = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnDemand);
            bool match = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".png" => decoder is PngBitmapDecoder,
                ".jpg" or ".jpeg" => decoder is JpegBitmapDecoder,
                ".gif" => decoder is GifBitmapDecoder,
                ".webp" => decoder.CodecInfo.MimeTypes.Split(',').Contains("image/webp"),
                _ => false
            };
            if (!match || decoder.Frames.Count == 0) throw new InvalidDataException($"图片格式与扩展名不符。{path}");
            long pixels = 0;
            foreach (var frame in decoder.Frames)
            {
                pixels += (long)frame.PixelWidth * frame.PixelHeight;
                if (pixels > 64L << 20) throw new InvalidDataException($"图片总像素过多。{path}");
                int stride = checked((frame.PixelWidth * frame.Format.BitsPerPixel + 7) / 8);
                frame.CopyPixels(new byte[checked(stride * frame.PixelHeight)], stride, 0);
            }
        }
        catch (Exception ex) when (ex is NotSupportedException or FileFormatException or ArgumentException or
            System.Runtime.InteropServices.COMException or InvalidOperationException)
        {
            throw new InvalidDataException($"无法解码图片，请检查文件类型及本机图片解码器。{path}", ex);
        }
    }

    private PublicFile Include(string name, string file)
    {
        if (Files.Any(f => f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("存在重名文件。" + name);
        var item = new PublicFile(name, file, new FileInfo(file).Length, PublicFile.Digest(file));
        Files.Add(item);
        return item;
    }

    private void Example(string file)
    {
        CheckPath(file);
        var doc = ThemeProject.Open(file);
        if (doc.Local.Pending != null || doc.Origin == null)
            throw new InvalidDataException($"{Path.GetFileName(file)} 仍是草稿，请更新成品后投稿。{doc.Local.Pending}");
        drafts.Add(ThemeProject.DraftPath(file), doc.Local.DraftHash);
        string prefix = "examples/" + Path.GetFileNameWithoutExtension(file) + "/";
        string name = prefix + "design.json";
        if (!new GalleryFile(name, doc.Origin.Hash).Valid()) throw new InvalidDataException("请修改案例文件名。" + file);
        if (ids.ContainsValue(doc.Origin.Id)) throw new InvalidDataException("插件 ID 重复。" + name);
        ids.Add(name, doc.Origin.Id);
        var plugin = Include("examples/" + Path.GetFileName(file), file);
        if (plugin.Hash != doc.Origin.Hash) throw new InvalidDataException("成品有变化，请重新预检。");
        Plugins.Add(plugin);
        var rendered = Native.Open(file);
        if (rendered.Origin?.Hash != plugin.Hash) throw new InvalidDataException("成品有变化，请重新预检。");
        designs.Add(name, PublicDesign.Create(doc, rendered, Files, prefix, generated.Add));
        string preview = Path.ChangeExtension(file, ".png");
        if (File.Exists(preview))
        {
            CheckPath(preview);
            Image(preview);
            Include(prefix + "preview.png", preview);
        }
        else
        {
            generated.Add(prefix + "preview.png", ThemeProject.Preview(file));
        }
    }

    internal static SubmissionPlan Scan(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (!Directory.Exists(path))
        {
            if (ThemeProject.Root(path) is { } root) return Scan(root);
            var single = new SubmissionPlan { Title = Path.GetFileNameWithoutExtension(path) };
            single.Example(path);
            return single;
        }
        if (!ThemeProject.IsRoot(path)) throw new InvalidDataException("请打开含 examples、materials 和 references 的工程。");
        CheckPath(path);
        var manifest = Path.Combine(path, "theme.json");
        ThemeCredits? credits = null;
        if (File.Exists(manifest))
        {
            CheckPath(manifest);
            if (new FileInfo(manifest).Length > 4 << 20) throw new InvalidDataException("主题清单过大。");
            credits = Gallery.Parse<ThemeCredits>(File.ReadAllBytes(manifest));
            if (new[] { credits.Title, credits.Author, credits.Version, credits.License, credits.Description, credits.Source }
                .Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("请补全 theme.json 中的作品与署名信息。");
        }
        var plan = new SubmissionPlan { Title = credits?.Title ?? Path.GetFileName(path), Credits = credits };
        var examples = Path.Combine(path, "examples");
        var materials = Path.Combine(path, "materials");
        var references = Path.Combine(path, "references");
        if (Directory.Exists(Path.Combine(path, ".nova"))) CheckPath(Path.Combine(path, ".nova"), privateMetadata: true);
        var marker = Path.Combine(path, ".nova", "project.json");
        if (File.Exists(marker))
        {
            CheckPath(marker, privateMetadata: true);
            if (new FileInfo(marker).Length > 16384) throw new InvalidDataException("工程标识文件过大。");
            using var metadata = JsonDocument.Parse(File.ReadAllBytes(marker));
            if (metadata.RootElement.TryGetProperty("id", out var id) && Guid.TryParse(id.GetString(), out var guid))
                plan.project = guid.ToString("N");
        }
        foreach (string file in ThemeProject.Drafts(examples))
            if (!File.Exists(file)) throw new InvalidDataException("请先完成草稿。" + Path.GetFileName(file));
        foreach (var file in Walk(materials))
        {
            Image(file);
            plan.Include("materials/" + Path.GetRelativePath(materials, file).Replace('\\', '/'), file);
        }
        var artifacts = Walk(examples).Where(file => file != Path.Combine(examples, ".gitkeep") || new FileInfo(file).Length > 0).ToArray();
        foreach (var file in artifacts.Where(f => f.EndsWith(".novaplugin", StringComparison.OrdinalIgnoreCase)))
        {
            if (Path.GetDirectoryName(file) != examples) throw new InvalidDataException("成品请直接放入 examples。" + file);
            plan.Example(file);
        }
        foreach (var file in artifacts.Where(PublicDesign.IsDesign))
        {
            if (plan.Plugins.Count > 0 || Directory.GetParent(file)?.Parent?.FullName != examples)
                throw new InvalidDataException("公开案例和本地成品请分开存放。");
            var name = Path.GetRelativePath(path, file).Replace('\\', '/');
            var doc = PublicDesign.Open(file, forReview: true);
            if (plan.ids.ContainsValue(doc.Id)) throw new InvalidDataException("案例 ID 重复。");
            plan.ids.Add(name, doc.Id);
            var design = plan.Include(name, file);
            plan.Designs.Add(design);
            string preview = Path.Combine(Path.GetDirectoryName(file)!, "preview.png");
            Image(preview);
            plan.Include(name[..^"design.json".Length] + "preview.png", preview);
            foreach (var resource in PublicDesign.Parse(design.Bytes(), name).Resources())
            {
                if (plan.Files.Any(f => f.Name == resource.Path && f.Hash == resource.Sha256)) continue;
                var asset = plan.Include(resource.Path, Path.GetFullPath(resource.Path, path));
                if (asset.Hash != resource.Sha256) throw new InvalidDataException("案例附件校验失败。" + resource.Path);
            }
        }
        foreach (var file in artifacts)
            if (!plan.Files.Any(f => StringComparer.OrdinalIgnoreCase.Equals(f.Path, file)))
                throw new InvalidDataException("examples 仅支持成对的本地插件与预览或公开案例。" + file);
        var refs = Walk(references).ToArray();
        string readme = Path.Combine(references, "README.md");
        foreach (var file in refs)
            if (!StringComparer.OrdinalIgnoreCase.Equals(file, readme)) Image(file);
        if (refs.Length > 0)
        {
            if (!File.Exists(readme) || new FileInfo(readme).Length > PluginReadme.Limit ||
                PluginReadme.Error(File.ReadAllText(readme, new UTF8Encoding(false, true)), out _) != null)
                throw new InvalidDataException("请在 references/README.md 中声明参考原作者、出处和已取得的授权。");
            plan.Include("references/README.md", readme);
        }
        if (plan.ids.Count == 0 && plan.Materials == 0) throw new InvalidDataException("请先保存皮肤，或将图片放入 materials。");
        foreach (var file in plan.Files.Except(plan.Plugins))
            if (!new GalleryFile(file.Name, file.Hash).Valid()) throw new InvalidDataException("不支持的公开文件名。" + file.Name);
        return plan;
    }

    private string VersionFor(SubmissionInfo? info, PublicDesign design) =>
        info?.Versions?.GetValueOrDefault(design.Doc.Id) ??
        (info != null && Plugins.Count == 1 ? info.Version : design.Version);

    private HashSet<string> OfficialScope(SubmissionInfo? info)
    {
        if (info?.Official != true)
        {
            if (info?.OfficialIds != null) throw new InvalidDataException("未申请官方代投，不能指定代投案例。");
            return [];
        }
        if (Plugins.Count == 0) throw new InvalidDataException("纯素材主题只能投稿至社区。");
        // Older callers and single-case projects request all cases. An explicit empty list never does.
        var requested = info.OfficialIds ?? ids.Values.ToArray();
        var selected = requested.ToHashSet(StringComparer.Ordinal);
        if (selected.Count == 0 || selected.Count != requested.Count || !selected.IsSubsetOf(ids.Values) ||
            info.Versions?.Keys.Any(id => !selected.Contains(id)) == true)
            throw new InvalidDataException("请核对代投案例和版本，至少选择一个本主题的案例，且不能重复。");
        if (!selected.IsSubsetOf(RelayCases.Select(d => d.Doc.Id)))
            throw new InvalidDataException("新版面板、部件贴图和动效可投稿至工坊社区，暂不支持官方代投。");
        return selected;
    }

    internal void CheckVersions(SubmissionInfo info, string registry)
    {
        var selected = OfficialScope(info);
        foreach (var design in designs.Values)
        {
            if (!selected.Contains(design.Doc.Id)) continue;
            string version = VersionFor(info, design);
            PluginVersion.Revision(version);
            var current = MarketSubmission.Published(registry, design.Doc.Id);
            if (MarketSubmission.VersionError(version, current) is { } error)
                throw new InvalidDataException($"《{design.Doc.Title}》{error}");
        }
    }

    internal SubmissionBundle Build(string output, SubmissionInfo? info)
    {
        info?.Validate();
        foreach (var (path, expected) in drafts)
            if ((File.Exists(path) ? PublicFile.Digest(path) : null) != expected)
                throw new InvalidDataException("编辑记录已变化，请重新预检。");
        var selected = OfficialScope(info);
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var jobs = new List<OfficialPlugin>();
        var recipes = new List<(string Name, string? Readme, string? Minimum)>();
        if (info != null && Designs.Count > 0) throw new InvalidDataException("请先编辑并保存为自己的作品。");
        var details = info == null ? Credits : new ThemeCredits(info.Title, info.Author, info.Version,
            info.Description, info.Source, info.License, info.AllowRemix);
        string official = Path.ChangeExtension(output, ".official");
        string stage = temp + ".official";
        if (info?.Official == true && (Directory.Exists(official) || File.Exists(official)))
            throw new InvalidDataException("官方候选目录已存在，请更换保存名称。");
        try
        {
            if (info?.Official == true) Directory.CreateDirectory(stage);
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                ZipArchiveEntry Member(string name)
                {
                    var entry = zip.CreateEntry(name);
                    entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
                    return entry;
                }
                foreach (var folder in new[] { "examples/", "materials/", "references/" })
                    if (!Entries.Any(f => f.StartsWith(folder, StringComparison.Ordinal))) Member(folder);
                void Write(string name, byte[] bytes)
                {
                    using var stream = Member(name).Open();
                    stream.Write(bytes);
                }
                foreach (var file in Files.Except(Plugins)) Write(file.Name, file.Bytes());
                foreach (var (name, bytes) in generated) Write(name, bytes);
                foreach (var plugin in Plugins)
                {
                    string name = "examples/" + Path.GetFileNameWithoutExtension(plugin.Name) + "/design.json";
                    var design = designs[name];
                    var doc = design.Doc;
                    var version = VersionFor(info, design);
                    PluginVersion.Revision(version);
                    var source = doc.Source;
                    if (details != null)
                    {
                        if (source != details.Source) source = source == "" ? details.Source : source + " · " + details.Source;
                        if (!string.IsNullOrWhiteSpace(doc.Author) && doc.Author != "未署名" && doc.Author != details.Author)
                            source += " · 原作者 " + doc.Author;
                        doc = doc with { Title = info != null && Plugins.Count == 1 ? info.Title : doc.Title,
                            Author = details.Author, License = details.License, Source = source };
                    }
                    Write(name, JsonSerializer.SerializeToUtf8Bytes(design with { Doc = doc, Version = version }, PublicDesign.Json));
                    var data = plugin.Bytes();
                    if (info?.Official != true || !selected.Contains(doc.Id)) continue;
                    var original = Path.Combine(stage, Guid.NewGuid().ToString("N") + ".novaplugin");
                    File.WriteAllBytes(original, data);
                    var compiled = Native.Open(original);
                    File.Delete(original);
                    var minimum = compiled.Origin?.ManifestLines.FirstOrDefault(l => l.StartsWith("min_nova: "))?[10..].Trim().Trim('"', '\'');
                    recipes.Add((name, info.Readme ?? compiled.Readme, minimum));
                }
                if (details != null)
                {
                    Write("theme.json", JsonSerializer.SerializeToUtf8Bytes(new { details.Title, details.Author, details.Version,
                        details.Description, details.Source, details.License, details.AllowRemix, Examples = ids }, PublicDesign.Metadata));
                    Write("README.md", Encoding.UTF8.GetBytes($"# {details.Title}\n\n{details.Description}\n\n作者　{details.Author}\n\n来源　{details.Source}\n\n许可　{details.License}\n"));
                }
            }
            var hash = PublicFile.Digest(temp);
            var bundle = new SubmissionBundle(output, hash, jobs);
            if (info?.Official == true || designs.Values.Any(d => d.Schema == 2))
            {
                using var snapshot = ZipFile.OpenRead(temp);
                byte[] Read(string name, int limit)
                {
                    var member = snapshot.GetEntry(name) ?? throw new InvalidDataException("缺少公开素材。");
                    if (member.Length <= 0 || member.Length > limit) throw new InvalidDataException("案例文件超出限制。");
                    using var stream = member.Open();
                    var data = new byte[member.Length];
                    stream.ReadExactly(data);
                    return data;
                }
                // Re-open generated V2 cases from the exact public bytes. A draft,
                // local variant or unlisted source file must not complete this check.
                foreach (var (name, original) in designs)
                    if (original.Schema == 2)
                        PublicDesign.Parse(Read(name, 4 << 20), name).Restore(Read, forReview: true);
                if (info?.Official == true)
                {
                    foreach (var (name, readme, minimum) in recipes)
                    {
                        var design = PublicDesign.Parse(Read(name, 4 << 20), name);
                        var doc = design.Restore(Read, true);
                        string file = doc.Id + ".novaplugin";
                        string digest = ReviewBuild.Export(doc, design.Version, info.Description, readme, minimum, Path.Combine(stage, file));
                        jobs.Add(new(doc.Id, design.Version, Path.Combine(official, file), digest, readme, minimum));
                    }
                    File.WriteAllBytes(Path.Combine(stage, "submission.json"), bundle.Receipt());
                    Directory.Move(stage, official);
                }
            }
            try { File.Move(temp, output); }
            catch
            {
                if (jobs.Count > 0) Directory.Move(official, stage);
                throw;
            }
            return bundle;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            if (Directory.Exists(stage)) Directory.Delete(stage, true);
        }
    }
}
