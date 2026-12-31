using System.IO;
using System.Text.Json;

namespace NovaStudio;

// Only the maintenance command and the creator's local preflight keep the original ID.
// Opening the same document in the editor still goes through the usual remix workflow.
internal static class ReviewBuild
{
    internal sealed record Recipe(string Id, string Version, string Sha256, string? Readme, string? Minimum,
        string? Description = null, bool PreserveResolution = false);

    internal static string Export(Document doc, string version, string description, string? readme, string? minimum,
        string output, bool preserveResolution = false)
    {
        if (doc.UsesV2 || doc.HasEffects)
            throw new InvalidDataException("新版面板、部件贴图和动效仅支持工坊社区投稿。");
        if (minimum != null && (!Version.TryParse(minimum, out var v) || v.ToString() != minimum))
            throw new InvalidDataException("原插件最低版本无效。");
        var origin = new PluginOrigin(doc.Id, "", version, minimum == null ? [] : [$"min_nova: \"{minimum}\""]);
        var candidate = doc with { Origin = origin, Readme = readme };
        // The normal export resamples decorations. A reviewed original may use the full-resolution save path.
        ThemePackage.Write(candidate, output, doc.Frame != null, true, preserveResolution, new(version, description));
        var check = ThemePackage.Open(output, true);
        if (check.Origin?.Id != doc.Id || check.Author != doc.Author || check.License != doc.License)
            throw new InvalidDataException("成品标识、作者或许可与案例不一致。");
        return check.Origin.Hash;
    }

    internal static void Run(string file, string recipe, string output)
    {
        if (!output.EndsWith(".novaplugin", StringComparison.OrdinalIgnoreCase) || File.Exists(output))
            throw new InvalidDataException("需要新的临时输出文件。");
        var job = Gallery.Parse<Recipe>(File.ReadAllBytes(recipe));
        var doc = PublicDesign.Open(file, forReview: true);
        string root = Directory.GetParent(Path.GetFullPath(file))!.Parent!.Parent!.FullName;
        var credits = Gallery.Parse<ThemeCredits>(File.ReadAllBytes(Path.Combine(root, "theme.json")));
        using var design = JsonDocument.Parse(File.ReadAllBytes(file));
        if (doc.Id != job.Id || design.RootElement.GetProperty("version").GetString() != job.Version ||
            doc.Author != credits.Author || doc.License != credits.License || !Gallery.Hash(job.Sha256))
            throw new InvalidDataException("投稿记录与社区案例不匹配。");
        string temporary = output + "." + Guid.NewGuid().ToString("N") + ".novaplugin";
        try
        {
            if (Export(doc, job.Version, job.Description ?? credits.Description, job.Readme, job.Minimum, temporary,
                job.PreserveResolution) != job.Sha256)
                throw new InvalidDataException("复建内容与授权摘要不一致，请重新预检。");
            File.Move(temporary, output);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
