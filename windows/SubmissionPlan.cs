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
    string License, bool Authorized, bool Official, bool AllowRemix, string? Readme = null)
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

internal sealed record OfficialPlugin(string Id, string Version, string Entry, string Hash);
internal sealed record SubmissionBundle(string Archive, string Sha256, IReadOnlyList<OfficialPlugin> Official);
internal interface ISubmissionService
{
    // Upload one reviewed community snapshot, then forward only the verified plugin entries on acceptance.
    Task<string> SubmitAsync(SubmissionBundle bundle, CancellationToken cancellation);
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
    internal ThemeCredits? Credits { get; private init; }
    internal readonly List<PublicFile> Files = [];
    internal readonly List<PublicFile> Plugins = [];
    internal int Materials => Files.Count(f => f.Name.StartsWith("materials/"));
    internal readonly List<string> Generated = [];
    private readonly Dictionary<string, string?> drafts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> ids = new(StringComparer.OrdinalIgnoreCase);

    private static void CheckLink(string path)
    {
        if (File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException($"投稿目录不接受链接或重定向。{path}");
    }

    private static IEnumerable<string> Walk(string dir)
    {
        CheckLink(dir);
        foreach (string file in Directory.EnumerateFileSystemEntries(dir).Order(StringComparer.OrdinalIgnoreCase))
        {
            CheckLink(file);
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
        CheckLink(file);
        var doc = ThemeProject.Open(file);
        if (doc.Local.Pending != null || doc.Origin == null)
            throw new InvalidDataException($"{Path.GetFileName(file)} 仍是草稿，请更新成品后投稿。{doc.Local.Pending}");
        drafts.Add(ThemeProject.DraftPath(file), doc.Local.DraftHash);
        string name = "examples/" + Path.GetFileName(file);
        if (ids.ContainsValue(doc.Origin.Id)) throw new InvalidDataException("插件 ID 重复。" + name);
        ids.Add(name, doc.Origin.Id);
        var plugin = Include(name, file);
        if (plugin.Hash != doc.Origin.Hash) throw new InvalidDataException("成品有变化，请重新预检。");
        Plugins.Add(plugin);
        string preview = Path.ChangeExtension(file, ".png");
        if (File.Exists(preview))
        {
            CheckLink(preview);
            Image(preview);
            Include(Path.ChangeExtension(name, ".png"), preview);
        }
        else
        {
            ThemeProject.Preview(file);
            Generated.Add(Path.ChangeExtension(name, ".png"));
        }
    }

    internal static SubmissionPlan Scan(string path)
    {
        if (!Directory.Exists(path))
        {
            if (ThemeProject.Root(path) is { } root) return Scan(root);
            var single = new SubmissionPlan { Title = Path.GetFileNameWithoutExtension(path) };
            single.Example(path);
            return single;
        }
        if (!ThemeProject.IsRoot(path)) throw new InvalidDataException("请打开含 examples、materials 和 references 的工程。");
        CheckLink(path);
        var manifest = Path.Combine(path, "theme.json");
        ThemeCredits? credits = null;
        if (File.Exists(manifest))
        {
            CheckLink(manifest);
            if (new FileInfo(manifest).Length > 4 << 20) throw new InvalidDataException("主题清单过大。");
            credits = Gallery.Parse<ThemeCredits>(File.ReadAllBytes(manifest));
            if (new[] { credits.Title, credits.Author, credits.Version, credits.License, credits.Description, credits.Source }
                .Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("请补全 theme.json 中的作品与署名信息。");
        }
        var plan = new SubmissionPlan { Title = credits?.Title ?? Path.GetFileName(path), Credits = credits };
        var examples = Path.Combine(path, "examples");
        var materials = Path.Combine(path, "materials");
        var references = Path.Combine(path, "references");
        if (Directory.Exists(Path.Combine(path, ".nova"))) CheckLink(Path.Combine(path, ".nova"));
        foreach (string file in ThemeProject.Drafts(examples))
            if (!File.Exists(file)) throw new InvalidDataException("请先完成草稿。" + Path.GetFileName(file));
        var artifacts = Walk(examples).Where(file => file != Path.Combine(examples, ".gitkeep") || new FileInfo(file).Length > 0).ToArray();
        foreach (var file in artifacts.Where(f => f.EndsWith(".novaplugin", StringComparison.OrdinalIgnoreCase)))
        {
            if (Path.GetDirectoryName(file) != examples) throw new InvalidDataException("成品请直接放入 examples。" + file);
            plan.Example(file);
        }
        foreach (var file in artifacts)
            if (!plan.Files.Any(f => StringComparer.OrdinalIgnoreCase.Equals(f.Path, file)))
                throw new InvalidDataException("examples 只放插件和同名 PNG 预览。" + file);
        foreach (var file in Walk(materials))
        {
            Image(file);
            plan.Include("materials/" + Path.GetRelativePath(materials, file).Replace('\\', '/'), file);
        }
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
        if (plan.Plugins.Count == 0 && plan.Materials == 0) throw new InvalidDataException("请先保存皮肤，或将图片放入 materials。");
        return plan;
    }

    internal SubmissionBundle Build(string output, SubmissionInfo? info)
    {
        info?.Validate();
        foreach (var (path, expected) in drafts)
            if ((File.Exists(path) ? PublicFile.Digest(path) : null) != expected)
                throw new InvalidDataException("编辑记录已变化，请重新预检。");
        if (info?.Official == true && Plugins.Count == 0) throw new InvalidDataException("纯素材主题只能投稿至社区。");
        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var jobs = new List<OfficialPlugin>();
        var work = Directory.CreateTempSubdirectory("nova-package-");
        try
        {
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var folder in new[] { "examples/", "materials/", "references/" })
                    if (!Files.Any(f => f.Name.StartsWith(folder, StringComparison.Ordinal))) zip.CreateEntry(folder);
                void Write(string name, byte[] bytes)
                {
                    using var stream = zip.CreateEntry(name).Open();
                    stream.Write(bytes);
                }
                foreach (var file in Files)
                {
                    var data = file.Bytes();
                    if (ids.TryGetValue(file.Name, out var id))
                    {
                        var original = Path.Combine(work.FullName, "original.novaplugin");
                        File.WriteAllBytes(original, data);
                        if (info != null)
                        {
                            var doc = Native.Open(original);
                            string source = doc.Source;
                            if (source != info.Source) source = source == "" ? info.Source : source + " · " + info.Source;
                            if (!string.IsNullOrWhiteSpace(doc.Author) && doc.Author != "未署名" && doc.Author != info.Author)
                                source += " · 原作者 " + doc.Author;
                            var updated = doc with { Title = Plugins.Count == 1 ? info.Title : doc.Title, Source = source,
                                Author = info.Author, License = info.License, Readme = info.Readme ?? doc.Readme };
                            string product = Path.Combine(work.FullName, Guid.NewGuid().ToString("N") + ".novaplugin");
                            Native.Export(updated, product, updated.Frame != null, true, true, new(info.Version, info.Description));
                            var check = ThemePackage.Open(product, info.Official);
                            if (check.Origin?.Id != id) throw new InvalidDataException("成品 ID 改变，请重新预检。");
                            data = File.ReadAllBytes(product);
                            if (info.Official) jobs.Add(new(id, info.Version, file.Name, check.Origin.Hash));
                        }
                        var preview = Path.ChangeExtension(file.Name, ".png");
                        if (Generated.Contains(preview)) Write(preview, ThemeProject.Preview(original));
                    }
                    Write(file.Name, data);
                }
                var details = info == null ? Credits : new ThemeCredits(info.Title, info.Author, info.Version,
                    info.Description, info.Source, info.License, info.AllowRemix);
                if (details != null)
                {
                    Write("theme.json", JsonSerializer.SerializeToUtf8Bytes(new { details.Title, details.Author, details.Version,
                        details.Description, details.Source, details.License, details.AllowRemix, Examples = ids }, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
                    Write("README.md", Encoding.UTF8.GetBytes($"# {details.Title}\n\n{details.Description}\n\n作者　{details.Author}\n\n来源　{details.Source}\n\n许可　{details.License}\n"));
                }
            }
            var hash = PublicFile.Digest(temp);
            File.Move(temp, output);
            return new(output, hash, jobs);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
            work.Delete(true);
        }
    }
}
