using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace NovaStudio;

// NOVASTAGE 1 follows nova_stage.h. A stage is declarative data, never a script or path.
internal sealed class StageEffect
{
    internal const int Limit = 16 * 1024;
    internal byte[] Data { get; }
    internal string Hash { get; }
    internal int Height { get; }
    internal record Op(string Name, int[] Args)
    {
        internal int Layer => Name is "image" or "blink" or "gather" ? Args[0] : 0;
    }
    internal Op[] Operations { get; }

    internal static StageEffect? TryImport(string path)
    {
        using var file = File.OpenRead(path);
        Span<byte> header = stackalloc byte["NOVASTAGE"u8.Length];
        if (file.Length < header.Length) return null;
        file.ReadExactly(header);
        if (!header.SequenceEqual("NOVASTAGE"u8)) return null;
        if (file.Length > Limit) throw new InvalidDataException("上沿动效不能超过 16 KiB。");
        byte[] data = new byte[file.Length];
        file.Position = 0;
        file.ReadExactly(data);
        return new(data);
    }

    internal StageEffect(byte[] data)
    {
        if (data.Length > Limit || data.Any(b => b is not (10 or 13 or >= 32 and <= 126)))
            throw new InvalidDataException("上沿动效请使用不含 BOM 的 ASCII 文本，最大 16 KiB。");
        string text = Encoding.ASCII.GetString(data).Replace("\r\n", "\n");
        var lines = (text.EndsWith('\n') ? text[..^1] : text).Split('\n');
        if (lines.Length is < 3 or > 34 || lines[0] != "NOVASTAGE 1" || text.Contains('\r'))
            throw new InvalidDataException("上沿动效需要 NOVASTAGE 1、height 和 1 至 32 行指令。");
        static InvalidDataException Invalid(int i) => new($"上沿动效第 {i + 1} 行指令、参数或资源用量无效。");
        Op Read(int i)
        {
            string line = lines[i];
            if (line.Length == 0 || line[0] == ' ' || line[^1] == ' ') throw Invalid(i);
            var words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (words.Length is < 2 or > 10) throw Invalid(i);
            var args = new int[words.Length - 1];
            for (int j = 0; j < args.Length; j++)
                if (words[j + 1].StartsWith('+') || !int.TryParse(words[j + 1],
                        NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out args[j])) throw Invalid(i);
            return new(words[0], args);
        }
        var height = Read(1);
        if (height.Name != "height" || height.Args is not [>= 1 and <= 512]) throw Invalid(1);
        Height = height.Args[0];
        int particles = 0;
        bool emitter = false, wake = false;
        Operations = new Op[lines.Length - 2];
        for (int i = 2; i < lines.Length; i++)
        {
            var op = Read(i);
            var a = op.Args;
            bool position(int j) => a[j] is >= -512 and <= 512;
            bool size(int j) => a[j] is >= 1 and <= 512;
            bool time(int j) => a[j] is >= 50 and <= 60000;
            bool count(int j) => a[j] is >= 1 and <= 1024 && (particles += a[j]) <= 2048;
            bool span() => a[0] is >= 0 and <= 512 && a[1] is >= 0 and <= 512 && position(2);
            if (op.Name is "image" or "blink" or "gather" &&
                (a.Length < 6 || a[0] is < 1 or > 16 || a[1] < 0 || a[1] > (op.Name == "image" ? 3 : 2) ||
                 !position(2) || !position(3) || !size(4) || !size(5))) throw Invalid(i);
            bool valid = op.Name switch
            {
                "image" => a.Length == 6,
                "blink" => a.Length == 8 && time(6) && time(7) && a[7] <= a[6],
                "gather" => a.Length == 9 && a[6] is >= 1 and <= 128 && time(7) && count(8),
                "pulse" => a.Length == 4 && position(0) && position(1) && a[2] is >= 1 and <= 128 && time(3),
                "halo" => a.Length == 6 && position(0) && position(1) && a[2] is >= 1 and <= 128 &&
                          time(3) && 1 <= a[4] && a[4] < a[5] && a[5] <= 100,
                "meter" => (a.Length == 6 || a.Length == 7 && a[6] is 0 or 1) &&
                           position(0) && position(1) && size(2) && size(3) &&
                           a[4] is >= 1 and <= 128 && a[5] is 0 or 1,
                "wake" => !wake && a.Length == 8 && position(0) && position(1) && a[2] is >= 10 and <= 300 &&
                          a[3] is >= 1 and <= 64 && a[4] is >= 100 and <= 3000 && a[5] <= 96 && count(5) &&
                          a[6] is >= 0 and <= 0xffffff && a[7] is >= 0 and <= 0xffffff,
                "wave" => (a.Length == 5 || a.Length == 8 && a[5] is >= 1 and <= 128 &&
                           a[6] is >= 4 and <= 32 && a[7] is >= 1 and <= 128) &&
                          span() && a[3] is >= 1 and <= 128 && a[4] is >= 1 and <= 256,
                "emit" => !emitter && a.Length == 7 && span() && a[3] is >= 0 and <= 20 && a[4] is 0 or 1 &&
                          a[5] is >= 1 and <= 32 && a[5] >= a[3] && a[6] is >= 1 and <= 256,
                "sparkle" or "ripple" => a.Length == 5 && span() && size(3) && count(4),
                _ => false
            };
            if (!valid) throw Invalid(i);
            emitter |= op.Name == "emit";
            wake |= op.Name == "wake";
            Operations[i - 2] = op;
        }
        Data = data;
        Hash = Native.Digest(data);
    }

    // Preserve all other bytes, including mixed line endings, spacing and leading zeros.
    internal StageEffect WithValue(int index, int argument, int value)
    {
        if (Operations[index].Args[argument] == value) return this;
        var lines = Encoding.ASCII.GetString(Data).Split('\n');
        var line = lines[index + 2];
        var token = Regex.Matches(line, @"[^ \r]+")[argument + 1];
        lines[index + 2] = line.Remove(token.Index, token.Length)
            .Insert(token.Index, value.ToString(CultureInfo.InvariantCulture));
        return new(Encoding.ASCII.GetBytes(string.Join('\n', lines)));
    }

    internal void Validate(Document doc, bool packaged = false)
    {
        if (doc.Frame == null) throw new InvalidDataException("上沿动效需要静态框体，请先取样建框。");
        var pad = packaged ? doc.Frame.Padding : Clearance.Resolve(doc, key => Native.Pixels(doc.Assets[key]));
        if (pad[1] < Height || pad[1] > 256)
            throw new InvalidDataException($"上沿动效需要至少 {Height} 的顶部留白，当前静态框体最多支持 256。");
        int last = Operations.Max(op => op.Layer);
        if (last > doc.Layers.Length || doc.Layers.Take(last).Any(l => l.Opacity <= 0))
            throw new InvalidDataException($"上沿动效引用 layer-{last}.png，请检查装饰数量和前 {last} 层的可见性。");
    }
}
