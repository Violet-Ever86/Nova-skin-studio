using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace NovaStudio;

// Local state is deliberately outside both the plugin schema and the public theme archive.
internal sealed record EditState(string? DraftHash = null, string? BaseId = null, string? StaticId = null,
    string? Pending = null, string? PreviewHash = null);

internal static class ThemeProject
{
    private const int NameLimit = 96;

    internal static string Local => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "星语皮肤工坊");
    internal static bool IsRoot(string folder) => Directory.Exists(Path.Combine(folder, "examples")) &&
        (File.Exists(Path.Combine(folder, ".nova", "project.json")) || File.Exists(Path.Combine(folder, "theme.json")) ||
        Directory.Exists(Path.Combine(folder, "materials")) && Directory.Exists(Path.Combine(folder, "references")));
    internal static string? Root(string file)
    {
        var folder = Directory.GetParent(Path.GetFullPath(file))!;
        return folder.Name.Equals("examples", StringComparison.OrdinalIgnoreCase) && folder.Parent is { } p && IsRoot(p.FullName)
            ? p.FullName : null;
    }

    // Always follow the open file. The library may already be browsing a different folder.
    internal static (string Parent, string Name) DerivativeLocation(string file)
    {
        var root = PublicDesign.IsDesign(file) ? PublicDesign.Location(file).Root :
            Root(file) is { } project ? new DirectoryInfo(project) : null;
        // A standalone download has no enclosing project to step out of.
        var (parent, name) = root?.Parent is { } container ? (container.FullName, root.Name) :
            (root?.FullName ?? Path.GetDirectoryName(Path.GetFullPath(file))!, Path.GetFileNameWithoutExtension(file));
        const string suffix = "-二创";
        return (parent, LimitName(name, NameLimit - suffix.Length) + suffix);
    }

    private static string LimitName(string name, int limit) => name.Length <= limit ? name :
        name[..(char.IsHighSurrogate(name[limit - 1]) ? limit - 1 : limit)].TrimEnd().TrimEnd('.');

    internal static string Unique(string folder, string title, string extension = ".novaplugin")
    {
        string name = string.Join("_", title.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        if (name.Length == 0) name = "未命名皮肤";
        name = LimitName(name, NameLimit);
        if (Regex.IsMatch(name, @"^(con|prn|aux|nul|com[1-9]|lpt[1-9])(\.|$)", RegexOptions.IgnoreCase)) name = "_" + name;
        for (int i = 1; ; i++)
        {
            string file = Path.Combine(folder, name + (i == 1 ? "" : $" ({i})") + extension);
            if (!File.Exists(file) && !Directory.Exists(file) && (extension == "" ||
                !File.Exists(DraftPath(file)) && !File.Exists(Path.ChangeExtension(file, ".png")))) return file;
        }
    }

    internal static string Create(string parent, string title)
    {
        Directory.CreateDirectory(parent);
        string root = Unique(parent, title, "");
        foreach (var name in new[] { "examples", "materials", "references", ".nova" }) Directory.CreateDirectory(Path.Combine(root, name));
        using var marker = new FileStream(Path.Combine(root, ".nova", "project.json"), FileMode.CreateNew);
        JsonSerializer.Serialize(marker, new { schema = 1, id = Guid.NewGuid().ToString("N") });
        return root;
    }

    internal static string DraftPath(string file) => Path.Combine(Root(file) ?? Path.GetDirectoryName(Path.GetFullPath(file))!,
        ".nova", "drafts", Path.GetFileName(file) + ".zip");

    internal static IEnumerable<string> Drafts(string folder)
    {
        string dir = Path.GetDirectoryName(DraftPath(Path.Combine(folder, "a.novaplugin")))!;
        if (!Directory.Exists(dir) || IsRoot(folder)) yield break;
        foreach (var path in Directory.EnumerateFiles(dir, "*.novaplugin.zip"))
            yield return Path.Combine(folder, Path.GetFileNameWithoutExtension(path));
    }

    // Fields omitted from the native bridge need an explicit, reversible representation.
    private sealed record Draft(int Schema, string? PluginHash, EditState State, Document Doc, string? Readme,
        InputRows Rows, Elements Elements, double ColumnGap, double CardRadius, double RowHeight, double ChipHeight,
        double ChipRadius, bool[] Mirrors, string? Motion = null, string? FocusDecoration = null, string? Stage = null)
    {
        internal static Draft From(Document d) => new(1, d.Origin?.Hash, d.Local with { DraftHash = null }, d, d.Readme,
            d.Style.Rows, d.Style.Elements, d.Style.ColumnGap, d.Style.CardRadius, d.Style.RowHeight,
            d.Style.ChipHeight, d.Style.ChipRadius, d.Layers.Select(l => l.Mirrored).ToArray(),
            d.Motion?.Hash, d.FocusDecoration?.Hash, d.Stage?.Hash);
    }

    internal static bool SameContent(Document a, Document b) =>
        JsonSerializer.Serialize(Draft.From(a)) == JsonSerializer.Serialize(Draft.From(b));

    private static string Hash(string file)
    {
        using var stream = File.OpenRead(file);
        return Convert.ToHexStringLower(SHA256.HashData(stream));
    }

    private static byte[] ReadEntry(ZipArchive zip, string name, int limit)
    {
        var entry = zip.GetEntry(name);
        if (entry == null || entry.Length < 1 || entry.Length > limit) throw new InvalidDataException($"文件缺失或过大。{name}");
        using var source = entry.Open();
        var data = new byte[entry.Length];
        source.ReadExactly(data);
        if (source.ReadByte() != -1) throw new InvalidDataException("文件长度不符。");
        return data;
    }

    internal static byte[] Preview(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        return ReadEntry(zip, "preview.png", 2 << 20);
    }

    private static void WriteDraft(string path, Document doc)
    {
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using (var stream = zip.CreateEntry("draft.json").Open()) JsonSerializer.Serialize(stream, Draft.From(doc));
        if (doc.Motion != null)
        {
            using var effect = zip.CreateEntry("motion.novafx", CompressionLevel.NoCompression).Open();
            effect.Write(doc.Motion.Data);
        }
        if (doc.FocusDecoration != null)
        {
            using var effect = zip.CreateEntry("focus.novafx", CompressionLevel.NoCompression).Open();
            effect.Write(doc.FocusDecoration.Data);
        }
        if (doc.Stage != null)
        {
            using var stage = zip.CreateEntry("stage.novafx", CompressionLevel.NoCompression).Open();
            stage.Write(doc.Stage.Data);
        }
        foreach (var (hash, data) in doc.Assets)
        {
            using var asset = zip.CreateEntry(hash + ".png", CompressionLevel.NoCompression).Open();
            asset.Write(data);
        }
    }

    internal static Document Open(string file)
    {
        var plugin = File.Exists(file) ? Native.Open(file) : null;
        var path = DraftPath(file);
        if (!File.Exists(path)) return plugin ?? throw new InvalidDataException("没有找到成品或编辑草稿。");
        return ReadDraft(path, plugin?.Origin);
    }

    private static Document ReadDraft(string path, PluginOrigin? origin)
    {
        using var zip = ZipFile.OpenRead(path);
        try
        {
            var d = JsonSerializer.Deserialize<Draft>(ReadEntry(zip, "draft.json", 4 << 20));
            if (d == null || d.Schema != 1 || d.Doc.Layers.Length != d.Mirrors.Length ||
                d.Rows == null || d.Elements == null || d.Doc.Style.Colors == null || d.State == null ||
                new[] { d.State.BaseId, d.State.StaticId }.Any(id => id != null && !Regex.IsMatch(id, @"\A[a-z0-9_-]{1,64}\z")))
                throw new InvalidDataException("不支持的编辑记录。");
            if (d.PluginHash != origin?.Hash || (origin == null && d.State.Pending == null))
                throw new InvalidDataException("插件与本地草稿不一致。请将插件复制到新位置单独打开，原草稿已保留。");
            var doc = d.Doc with
            {
                Origin = origin, Readme = d.Readme, Local = d.State with { DraftHash = Hash(path) },
                Layers = d.Doc.Layers.Select((l, i) => l with { Mirrored = d.Mirrors[i] }).ToArray(),
                Style = d.Doc.Style with { Rows = d.Rows, Elements = d.Elements, ColumnGap = d.ColumnGap,
                    CardRadius = d.CardRadius, RowHeight = d.RowHeight, ChipHeight = d.ChipHeight, ChipRadius = d.ChipRadius }
            };
            long remaining = 192L << 20;
            if (zip.Entries.Count > 132 || doc.Layers.Length > 256) throw new InvalidDataException("草稿内容超出限制。");
            if (zip.Entries.Count(e => e.FullName == "stage.novafx") != (d.Stage == null ? 0 : 1))
                throw new InvalidDataException("草稿上沿动效声明与附件不符。");
            if (d.Stage != null)
            {
                var data = ReadEntry(zip, "stage.novafx", StageEffect.Limit);
                if (Native.Digest(data) != d.Stage) throw new InvalidDataException("草稿上沿动效校验失败。");
                doc = doc with { Stage = new(data) };
            }
            if (d.Motion != null)
            {
                var data = ReadEntry(zip, "motion.novafx", SkinEffect.Limit);
                if (Native.Digest(data) != d.Motion) throw new InvalidDataException("草稿动效校验失败。");
                doc = doc with { Motion = new(data) };
            }
            if (d.FocusDecoration != null)
            {
                var data = ReadEntry(zip, "focus.novafx", SkinEffect.Limit);
                if (Native.Digest(data) != d.FocusDecoration) throw new InvalidDataException("草稿候选框装饰校验失败。");
                doc = doc with { FocusDecoration = new(data, true) };
            }
            foreach (var hash in doc.References())
            {
                var bytes = ReadEntry(zip, hash + ".png", (int)Math.Min(remaining, 16 << 20));
                if (Native.Digest(bytes) != hash) throw new InvalidDataException("草稿原图校验失败。");
                doc.Assets.Add(hash, bytes);
                remaining -= bytes.Length;
            }
            Native.Validate(doc);
            return doc;
        }
        catch (Exception ex) when (ex is JsonException or NullReferenceException or ArgumentException or InvalidOperationException)
        {
            throw new InvalidDataException("无法读取编辑记录。", ex);
        }
    }

    internal static Document Save(Document doc, string path)
    {
        path = Path.GetFullPath(path);
        if (!Directory.Exists(Path.GetDirectoryName(path))) throw new InvalidDataException("保存目录不存在。");
        Native.Validate(doc);
        string draft = DraftPath(path), preview = Path.ChangeExtension(path, ".png");
        string? current = File.Exists(path) ? doc.Origin?.Hash : null;
        string? originalDraft = doc.Local.DraftHash;
        string? priorPreview = File.Exists(preview) ? Hash(preview) : null;
        Directory.CreateDirectory(Path.GetDirectoryName(draft)!);
        var changes = new List<(string Target, string Temp, string? OldHash)>();
        string Stage(string target, string? expected)
        {
            var temp = Path.Combine(Path.GetDirectoryName(target)!, ".studio-" + Guid.NewGuid().ToString("N") + Path.GetExtension(target));
            changes.Add((target, temp, expected));
            return temp;
        }
        try
        {
            var local = doc.Local with { Pending = null };
            if (doc.Origin is { Id.Length: > 0, HasImages: bool wasStatic } old)
                local = wasStatic ? local with { StaticId = old.Id } : local with { BaseId = old.Id };
            var visible = (doc with { Layers = doc.Layers.Where(l => l.Opacity > 0).ToArray() }).Pruned();
            var variant = doc.HasImages ? local.StaticId : local.BaseId;
            if (variant != null && doc.Origin != null)
                visible = visible with { Origin = doc.Origin with { Id = variant, HasImages = doc.HasImages } };
            var plugin = Stage(path, current);
            PluginOrigin? next = null;
            try
            {
                if (!visible.HasImages && visible.Layers.Length > 0)
                    throw new InvalidDataException("请先取样建框或添加一个部件贴图。");
                next = Native.Save(visible, plugin);
            }
            catch (InvalidDataException ex) when (ex.InnerException is not IOException)
            {
                changes.RemoveAt(0);
                local = local with { Pending = ex.Message };
            }
            if (next != null)
            {
                doc = doc with { Origin = next };
                local = doc.HasImages ? local with { StaticId = next.Id } : local with { BaseId = next.Id };
                // Only replace generated previews. Hand-drawn or externally edited previews belong to the author.
                if (priorPreview == null || priorPreview == local.PreviewHash)
                {
                    var data = Preview(plugin);
                    File.WriteAllBytes(Stage(preview, priorPreview), data);
                    local = local with { PreviewHash = Native.Digest(data) };
                }
            }
            else if (string.IsNullOrEmpty(doc.Origin?.Hash)) doc = doc with { Origin = null };
            var staged = Stage(draft, originalDraft);
            doc = doc with { Local = local };
            WriteDraft(staged, doc);
            var check = ReadDraft(staged, doc.Origin);
            if (!SameContent(check, doc)) throw new InvalidDataException("编辑记录回读不一致。");
            if (next == null) Verify(path, current);
            Install(changes);
            return doc with { Local = check.Local };
        }
        finally
        {
            foreach (var item in changes) if (File.Exists(item.Temp)) File.Delete(item.Temp);
        }
    }

    internal static void VerifyCurrent(Document doc, string file)
    {
        Verify(file, doc.Origin?.Hash);
        Verify(DraftPath(file), doc.Local.DraftHash);
    }

    private static void Verify(string file, string? expected)
    {
        if ((File.Exists(file) ? Hash(file) : null) != expected)
            throw new InvalidDataException($"文件已被修改，请另存为。{Path.GetFileName(file)}");
    }

    // Stage and validate all outputs before replacing any of them. Roll back a partially installed set.
    private static void Install(List<(string Target, string Temp, string? OldHash)> files)
    {
        var completed = new Stack<(string Target, string? Backup)>();
        try
        {
            foreach (var (target, temp, prior) in files)
            {
                Verify(target, prior);
                string? backup = prior == null ? null : temp + ".bak";
                if (backup == null) File.Move(temp, target);
                else File.Replace(temp, target, backup);
                completed.Push((target, backup));
            }
        }
        catch
        {
            foreach (var (target, backup) in completed)
            {
                if (backup != null) File.Move(backup, target, true);
                else File.Delete(target);
            }
            throw;
        }
        foreach (var (_, backup) in completed)
            if (backup != null) File.Delete(backup);
    }
}
