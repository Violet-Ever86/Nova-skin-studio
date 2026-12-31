using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace NovaStudio;

// The desktop only writes community sources. Maintainers deliver approved plugins separately.
internal sealed class SubmissionService(GitHubAuth auth)
{
    internal const string Studio = "Violet-Ever86/Nova-skin-studio";
    private const string Repo = "repos/" + Studio;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromMinutes(2), MaxResponseContentBufferSize = 16 << 20 };
    internal static SubmissionService? Configured()
    {
        string? id = typeof(SubmissionService).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(x => x.Key == "GitHubClientId")?.Value
            ?? Environment.GetEnvironmentVariable("STUDIO_GITHUB_CLIENT_ID")?.Trim();
        return GitHubAuth.ValidClient(id) ? new(new GitHubAuth(id!, Client, Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NovaSkinStudio"))) : null;
    }
    internal GitHubAuth Auth => auth;
    private static string Sha(JsonElement item)
    {
        string? hash = item.GetProperty("sha").GetString();
        return Gallery.Hash(hash, 40) ? hash! : throw new InvalidDataException("GitHub 未返回有效提交标识。");
    }

    private async Task<string> Fork(GitHubUser user, string revision, CancellationToken cancel)
    {
        string owner = user.Login + "/Nova-skin-studio";
        if (owner.Equals(Studio, StringComparison.OrdinalIgnoreCase)) return Repo;
        string fork = "repos/" + owner;
        var repo = await auth.Api(fork, cancel, optional: true);
        if (repo.ValueKind == JsonValueKind.Undefined)
        {
            await auth.Api(Repo + "/forks", cancel, new { default_branch_only = false });
            for (int i = 0; i < 30; i++)
            {
                await auth.Wait(cancel);
                repo = await auth.Api(fork, cancel, optional: true);
                if (repo.ValueKind != JsonValueKind.Undefined) break;
            }
            if (repo.ValueKind == JsonValueKind.Undefined) throw new InvalidDataException("Fork 正在创建，请稍后再试。");
        }
        if (!string.Equals(repo.GetProperty("full_name").GetString(), owner, StringComparison.OrdinalIgnoreCase) ||
            !repo.GetProperty("fork").GetBoolean() || repo.GetProperty("owner").GetProperty("id").GetInt64() != user.Id ||
            !string.Equals(repo.GetProperty("parent").GetProperty("full_name").GetString(), Studio, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("同名仓库不属于工坊的 Fork，未向该仓库写入。");
        for (int i = 0; i < 30; i++)
        {
            var commit = await auth.Api(fork + "/git/commits/" + revision, cancel, optional: true);
            if (commit.ValueKind != JsonValueKind.Undefined && Sha(commit) == revision) return fork;
            await auth.Wait(cancel);
        }
        throw new InvalidDataException("个人 Fork 暂未就绪，请稍后重试。");
    }

    private async Task<byte[]> ReadFile(string path, string revision, CancellationToken cancel, bool optional = false)
    {
        var result = await auth.Api($"{Repo}/contents/{path}?ref={revision}", cancel, optional: optional);
        if (result.ValueKind == JsonValueKind.Undefined) return [];
        if (result.GetProperty("encoding").GetString() != "base64")
            throw new InvalidDataException("社区清单过大，请联系维护者。");
        return Convert.FromBase64String(result.GetProperty("content").GetString()!);
    }

    private static byte[] Read(ZipArchiveEntry entry)
    {
        using var input = entry.Open();
        byte[] data = new byte[entry.Length];
        input.ReadExactly(data);
        return data;
    }

    internal async Task<int> SubmitAsync(GitHubUser user, string theme, SubmissionBundle bundle,
        Action<string> progress, CancellationToken cancel)
    {
        if (!Gallery.Id(theme)) throw new InvalidDataException("无效主题 ID。");
        using var input = File.OpenRead(bundle.Archive);
        if (input.Length > 128 << 20 || Convert.ToHexStringLower(await SHA256.HashDataAsync(input, cancel)) != bundle.Sha256)
            throw new InvalidDataException("投稿快照过大或已改变。");
        input.Position = 0;
        using var zip = new ZipArchive(input, ZipArchiveMode.Read);
        var files = zip.Entries.Where(e => e.Name != "").ToArray();
        if (files.Length > 500 || files.Sum(e => e.Length) > 256 << 20 ||
            files.Select(e => e.FullName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length ||
            files.Any(e => e.Length <= 0 || e.Length > GalleryFile.SizeLimit(e.FullName) ||
                !new GalleryFile(e.FullName, bundle.Sha256).Valid()))
            throw new InvalidDataException("请检查公开文件名、数量和体积。");
        var manifest = JsonNode.Parse(Read(files.Single(e => e.FullName == "theme.json")))!.AsObject();
        var manifestEntries = manifest["examples"]!.AsObject();
        var examples = manifestEntries.Select(pair => pair.Value!.GetValue<string>()).ToHashSet();
        var selected = bundle.Official.Select(job => job.Id).ToHashSet();
        if (examples.Count != manifestEntries.Count || !examples.All(Gallery.Id) ||
            selected.Count != bundle.Official.Count || !selected.IsSubsetOf(examples))
            throw new InvalidDataException("投稿案例与授权范围不一致。");
        // Match each design against its exact public files before creating a
        // fork. This also covers community-only designs in a mixed submission.
        var required = new HashSet<string>(StringComparer.Ordinal);
        var verified = new HashSet<GalleryFile>();
        void Verify(GalleryFile file)
        {
            if (!verified.Add(file)) return;
            if (zip.GetEntry(file.Path) is not { } asset || Native.Digest(Read(asset)) != file.Sha256)
                throw new InvalidDataException("公开附件缺失或校验失败。" + file.Path);
            required.Add(file.Path);
        }
        var jobs = bundle.Official.ToDictionary(j => j.Id);
        foreach (var (name, id) in manifestEntries)
        {
            if (!name.EndsWith("/design.json", StringComparison.Ordinal) ||
                zip.GetEntry(name) is not { } entry)
                throw new InvalidDataException("缺少公开案例。" + name);
            var design = PublicDesign.Parse(Read(entry), name);
            string preview = name[..^"design.json".Length] + "preview.png";
            if (design.Doc.Id != id!.GetValue<string>() || zip.GetEntry(preview) == null)
                throw new InvalidDataException("公开案例与清单或预览不一致。" + name);
            required.Add(name);
            required.Add(preview);
            foreach (var resource in design.Resources()) Verify(resource);
            if (jobs.TryGetValue(design.Doc.Id, out var job) &&
                (!SubmissionPlan.CanRelay(design) || design.Version != job.Version || !Gallery.Hash(job.Hash)))
                throw new InvalidDataException("请核对官方代投案例的格式、版本和复建摘要。");
        }
        if (files.Any(f => f.FullName.StartsWith("examples/", StringComparison.Ordinal) && !required.Contains(f.FullName)))
            throw new InvalidDataException("投稿包包含未声明的案例或附件。");
        var receipt = JsonNode.Parse(bundle.Receipt())!;
        receipt["githubUserId"] = user.Id;
        manifest["submission"] = receipt;
        manifest["id"] = theme;
        var metadata = JsonSerializer.SerializeToUtf8Bytes(manifest, PublicDesign.Metadata);
        if (metadata.Length > 512 << 10) throw new InvalidDataException("在线投稿说明过长，请缩短插件 README。");
        var folder = "skins/" + theme;
        var branch = "studio/" + theme + "/" + Convert.ToHexStringLower(SHA256.HashData(metadata))[..24];
        progress("正在核对社区版本和提交账号…");
        var head = await auth.Api(Repo + "/branches/gallery", cancel);
        var revision = Sha(head.GetProperty("commit"));
        var baseline = Sha(head.GetProperty("commit").GetProperty("commit").GetProperty("tree"));
        var index = GalleryIndex.Parse(await ReadFile("catalog.json", revision, cancel));
        if (index.Schema != 2 || index.Themes.Any(t => t.Id != theme && t.Examples.Any(e => examples.Contains(e.Id))))
            throw new InvalidDataException("案例 ID 已被其他主题收录。二创请先另存为独立作品。");
        var current = index.Themes.SingleOrDefault(t => t.Id == theme);
        var previous = await ReadFile(folder + "/theme.json", revision, cancel, true);
        if (previous.Length > 0 || current != null)
        {
            if (current == null || previous.Length == 0 || Native.Digest(previous) != current.ManifestSha256)
                throw new InvalidDataException("社区目录正在更新，请稍后重试。");
            var prior = JsonNode.Parse(previous)!;
            if (prior["submission"]?["githubUserId"]?.GetValue<long>() != user.Id)
                throw new InvalidDataException("该主题未绑定当前账号，请联系维护者核对归属。");
            if (prior["submission"]?["communitySha256"]?.GetValue<string>() == bundle.Sha256 &&
                JsonNode.DeepEquals(prior["submission"], receipt))
                throw new InvalidDataException("这一版已收录，无需重复投稿。");
            if (PluginVersion.Compare(manifest["version"]!.GetValue<string>(), current.Version) <= 0 ||
                current.Examples.Any(e => !examples.Contains(e.Id)))
                throw new InvalidDataException("请提高主题版本并保留原有案例。删除案例请联系维护者。");
            foreach (string key in new[] { "reviews", "legacyHashes" })
                if (prior[key] != null) manifest[key] = prior[key]!.DeepClone();
            metadata = JsonSerializer.SerializeToUtf8Bytes(manifest, PublicDesign.Metadata);
        }

        progress("正在准备 GitHub 社区投稿分支…");
        var target = await Fork(user, revision, cancel);
        string source = user.Login + ":" + branch;
        var pulls = await auth.Api(Repo + "/pulls?state=all&base=gallery&head=" + Uri.EscapeDataString(source), cancel);
        if (pulls.GetArrayLength() > 0) return pulls[0].GetProperty("number").GetInt32();
        var entries = new List<object>();
        var blobs = new Dictionary<string, string>();
        foreach (var file in files)
        {
            cancel.ThrowIfCancellationRequested();
            progress($"正在上传公开工程　{entries.Count + 1} / {files.Length}");
            byte[] bytes = file.FullName == "theme.json" ? metadata : Read(file);
            var hash = Native.Digest(bytes);
            if (!blobs.TryGetValue(hash, out string? blob))
            {
                blob = Sha(await auth.Api(target + "/git/blobs", cancel,
                    new { encoding = "base64", content = Convert.ToBase64String(bytes) }));
                blobs.Add(hash, blob);
            }
            entries.Add(new { path = file.FullName, mode = "100644", type = "blob", sha = blob });
        }
        var subtree = Sha(await auth.Api(target + "/git/trees", cancel, new { tree = entries }));
        var tree = Sha(await auth.Api(target + "/git/trees", cancel, new
        {
            base_tree = baseline, tree = new[] { new { path = folder, mode = "040000", type = "tree", sha = subtree } }
        }));
        progress("正在创建社区审核请求…");
        var existing = await auth.Api(target + "/git/ref/heads/" + branch, cancel, optional: true);
        if (existing.ValueKind == JsonValueKind.Undefined)
        {
            var commit = await auth.Api(target + "/git/commits", cancel,
                new { message = $"提交社区作品 {theme}", tree, parents = new[] { revision } });
            await auth.Api(target + "/git/refs", cancel, new { @ref = "refs/heads/" + branch, sha = Sha(commit) });
        }
        else
        {
            var prior = await auth.Api(target + "/git/commits/" + Sha(existing.GetProperty("object")), cancel);
            if (Sha(prior.GetProperty("tree")) != tree)
                throw new InvalidDataException("远端已有不同的投稿分支。请查看「我的投稿」，原分支已保留。");
        }
        var pr = await auth.Api(Repo + "/pulls", cancel, new
        {
            title = $"社区投稿 · {manifest["title"]!.GetValue<string>().ReplaceLineEndings(" ").Replace('@', '＠')}",
            head = target == Repo ? branch : source, @base = "gallery", maintainer_can_modify = false,
            body = $"主题 \u0060{theme}\u0060\n\n已确认公开授权。" + (bundle.Official.Count == 0 ?
                "仅投稿社区。" : $"另申请工坊代投官方市场，共 {bundle.Official.Count} 个案例。")
        });
        return pr.GetProperty("number").GetInt32();
    }
}
