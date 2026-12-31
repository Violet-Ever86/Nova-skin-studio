using System.Text;

namespace NovaStudio;

internal static class PluginReadme
{
    public const int Limit = 256 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string? Error(string text, out int bytes)
    {
        bytes = 0;
        try { bytes = Utf8.GetByteCount(text); }
        catch (EncoderFallbackException) { return "说明中有无效的 Unicode 字符。"; }
        if (bytes > Limit) return "超过 256 KiB，请缩短说明。";
        if (text.Contains('\0')) return "说明中不能包含空字符。";
        return string.IsNullOrWhiteSpace(text) ? "请输入说明或恢复自动生成。" : null;
    }

    // Match src/formats/export.cpp exactly so reopening a generated README
    // keeps the title, optional credit and variant dynamic.
    public static string Automatic(Document doc)
    {
        static string Escape(string value)
        {
            var output = new StringBuilder();
            foreach (char c in value)
            {
                if ("\\`*_{}[]<>#!~|".Contains(c)) output.Append('\\');
                output.Append(c);
            }
            return output.ToString();
        }
        string text = "# " + Escape(doc.Title);
        if (doc.Source.Length > 0 && !doc.Source.Contains('/'))
            text += "\n\n素材来源：" + Escape(doc.Source);
        text += doc.Style.Appearance == "dark" ? "\n\nNova 深色主题。" : "\n\nNova 浅色主题。";
        text += doc.Components.Count > 0 ? "显示部件、图片框体和装饰需要静态图片组件。缺少组件时可使用基础配色。"
            : doc.Frame != null ? "显示图片框体和装饰需要静态图片组件。缺少组件时可使用基础配色。"
                                  : "使用基础配色和间距，无需图片组件。";
        if (doc.UsesV2) text += "完整外观需要 Nova beta.15 或更新版本。";
        if (doc.Style.Panel.Mode == "input_box") text += "输入框模式会暂存数字、标点和英文。";
        if (doc.Motion?.Target == EffectTarget.MainRow) text += "动效跟随主输入区。";
        if (doc.Motion?.Target == EffectTarget.CandidateList) text += "动效仅在备选栏内播放。";
        if (doc.FocusDecoration != null) text += doc.FocusDecoration.Target == EffectTarget.Current
            ? "装饰跟随当前备选项。" : "含跟随当前选中词的候选框装饰。";
        if (doc.Motion?.Target is EffectTarget.MainRow or EffectTarget.CandidateList ||
            doc.FocusDecoration?.Target == EffectTarget.Current)
            text += "分区动效需要配套 beta.15 FX.2 或兼容版本。";
        if (doc.Stage != null) text += "上沿联动需 v2-pre 宿主和动效渲染组件，未启用时显示静态图层。";
        else if (doc.HasPlayback) text += "显示特效需选装 Windows 动效组件。";
        return text + "\n\n![候选窗预览](preview.png)\n\n示例文字仅供预览，实际字体和排版由输入法决定。\n";
    }

    // Beta.10 ThemePreview.h shows the packaged screenshot separately.
    public static string ClientText(string text) => string.Join("\r\n",
        text.ReplaceLineEndings("\n").Split('\n').Where(line =>
        {
            var value = line.Trim();
            int end = value.IndexOf(']');
            return !(value.StartsWith("![", StringComparison.Ordinal) && end >= 0 && value[end..] == "](preview.png)");
        }));
}
