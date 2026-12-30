using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace NovaStudio;

internal enum EffectTarget : uint { Default, MainRow, CandidateList, Current }

// Import-only media. The shared core owns the parsed timeline, never a pointer into managed memory.
internal sealed class SkinEffect
{
    internal const int Limit = 4 << 20;
    internal byte[] Data { get; }
    internal string Hash { get; }
    internal int Anchor { get; }
    internal EffectTarget Target { get; }
    internal bool Viewport { get; }
    internal int Count { get; }
    internal BitmapSource Atlas { get; }
    internal long Footprint => Data.Length + (long)Atlas.PixelWidth * Atlas.PixelHeight * 4;
    internal string Label => $"{Position} · {Count} 帧";
    private string Position => Target switch
    {
        EffectTarget.MainRow => "主输入区",
        EffectTarget.CandidateList => "备选栏",
        EffectTarget.Current => "当前项",
        _ => Kind
    };
    internal string Kind => Anchor switch
    {
        0 => Viewport ? "视窗" : "背景", 1 => "左侧", 2 => "右侧", 3 => "落印", 4 => "滑动", 5 => "飞行", _ => "装饰"
    };
    private readonly Native.EffectHandle spec;

    internal SkinEffect(byte[] data, bool focus = false)
    {
        (spec, int[] meta) = Native.OpenEffect(data);
        Anchor = meta[0];
        Target = Native.TargetsAvailable ? Native.ns_fx_target(spec) : EffectTarget.Default;
        Viewport = Anchor == 0 && data.AsSpan(0, meta[2]).IndexOf("\nviewport=1\n"u8) >= 0;
        if (focus != (Anchor >= 3))
        {
            spec.Dispose();
            throw new InvalidDataException(focus ? "这是皮肤动效，请用「导入动效」。" : "这是候选框装饰，请用「候选框装饰」。");
        }
        Count = meta[1];
        Data = data;
        Hash = Native.Digest(data);
        Atlas = Native.Pixels(data[meta[2]..]);
        if (Atlas.PixelWidth != meta[3] || Atlas.PixelHeight != meta[4])
            throw new InvalidDataException("动效图集尺寸不符。");
    }

    internal readonly record struct Frame(Rect SourceRect, Rect Destination, uint Next)
    {
        // CopyPixels uses whole pixels. Rendering keeps fractional viewport edges.
        public Int32Rect Source => new((int)SourceRect.X, (int)SourceRect.Y, (int)SourceRect.Width, (int)SourceRect.Height);
    }
    internal Frame Sample(Rect panel, ulong elapsed, ulong quiet, bool upward = false) =>
        Native.SampleEffect(spec, panel, elapsed, quiet, upward);

    internal static SkinEffect Import(string path, bool focus = false)
    {
        bool png = focus && Path.GetExtension(path).Equals(".png", StringComparison.OrdinalIgnoreCase);
        bool gif = Path.GetExtension(path).Equals(".gif", StringComparison.OrdinalIgnoreCase);
        if ((focus && gif) || !png && !gif && !Path.GetExtension(path).Equals(".novafx", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException(focus ? "请导入候选框 NOVAFX 或 PNG。" : "请导入 NOVAFX 动效包或 GIF。");
        using var file = File.OpenRead(path);
        if (file.Length < 1 || file.Length > (gif ? 16 << 20 : Limit))
            throw new InvalidDataException("动效包最大 4 MiB，GIF 最大 16 MiB。");
        byte[] data = new byte[file.Length];
        file.ReadExactly(data);
        return new SkinEffect(png ? Native.FocusPng(data) : gif ? Gif.Decode(data) : data, focus);
    }
}

internal static unsafe partial class Native
{
    internal sealed class EffectHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public EffectHandle() : base(true) { }
        protected override bool ReleaseHandle() { ns_fx_release(handle); return true; }
    }

    [LibraryImport(Library)] private static partial uint ns_focus_version();
    [LibraryImport(Library)] private static partial int ns_focus_sample(EffectHandle player, double* scene,
        ulong elapsed, uint reduced, double* output, out uint next);
    [LibraryImport(Library)] private static partial int ns_focus_png(byte* data, ulong size, out nint owner, out Bytes encoded);
    [LibraryImport(Library)] private static partial uint ns_fx_version();
    [LibraryImport(Library)] private static partial uint ns_fx_target_version();
    [LibraryImport(Library)] internal static partial EffectTarget ns_fx_target(EffectHandle effect);
    [LibraryImport(Library)] private static partial int ns_fx_open(byte* data, ulong size, out EffectHandle effect, int* info);
    [LibraryImport(Library)] private static partial void ns_fx_release(nint effect);
    [LibraryImport(Library)] private static partial int ns_fx_sample_layout(EffectHandle effect, double* panel,
        ulong elapsed, ulong quiet, uint upward, double* output, out uint next);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate int DecodePatch(uint index, nint output, ulong size, nint user);
    [LibraryImport(Library)] private static partial int ns_gif_import(uint w, uint h, int repeats, uint* frames,
        uint count, nint callback, nint user, out nint owner, out Bytes encoded);

    internal static bool EffectsAvailable
    {
        get
        {
            CheckAbi();
            try { return ns_fx_version() == 1; }
            catch (EntryPointNotFoundException) { return false; }
        }
    }

    internal static bool TargetsAvailable
    {
        get
        {
            try { return EffectsAvailable && ns_fx_target_version() == 1; }
            catch (EntryPointNotFoundException) { return false; }
        }
    }

    internal static bool FocusAvailable
    {
        get
        {
            try { return EffectsAvailable && ns_focus_version() == 1; }
            catch (EntryPointNotFoundException) { return false; }
        }
    }

    internal static byte[] FocusPng(byte[] data)
    {
        if (!FocusAvailable) throw new InvalidDataException("当前工坊未包含候选框装饰模块。");
        fixed (byte* p = data)
        {
            int status = ns_focus_png(p, (ulong)data.Length, out var owner, out var encoded);
            try { Check(status); return encoded.Copy(SkinEffect.Limit); }
            finally { ns_display_release(owner); }
        }
    }

    internal static SkinEffect.Frame SampleFocus(EffectHandle player, Rect panel, Rect focus, ulong elapsed, bool reduced)
    {
        double* input = stackalloc double[8] { panel.X, panel.Y, panel.Width, panel.Height,
            focus.X, focus.Y, focus.Width, focus.Height };
        double* a = stackalloc double[8];
        Check(ns_focus_sample(player, input, elapsed, reduced ? 1u : 0u, a, out uint next));
        return new(new(a[0], a[1], a[2], a[3]), new(a[4], a[5], a[6], a[7]), next);
    }

    internal static (EffectHandle, int[]) OpenEffect(byte[] data)
    {
        if (!EffectsAvailable) throw new InvalidDataException("当前工坊未包含 nova-ui 动效模块。");
        int[] meta = new int[5];
        fixed (byte* p = data)
        fixed (int* info = meta)
        {
            Check(ns_fx_open(p, (ulong)data.Length, out var result, info));
            return (result, meta);
        }
    }

    internal static SkinEffect.Frame SampleEffect(EffectHandle spec, Rect panel, ulong elapsed, ulong quiet, bool upward)
    {
        double* input = stackalloc double[4] { panel.X, panel.Y, panel.Width, panel.Height };
        double* a = stackalloc double[8];
        Check(ns_fx_sample_layout(spec, input, elapsed, quiet, upward ? 1u : 0u, a, out uint next));
        return new(new(a[0], a[1], a[2], a[3]), new(a[4], a[5], a[6], a[7]), next);
    }

    internal static byte[] ComposeGif(uint w, uint h, int repeats, uint[] frames, Stream stream)
    {
        if (!EffectsAvailable) throw new InvalidDataException("当前工坊未包含 nova-ui 动效模块。");
        // Construct WIC only after the full GIF has passed both the structural and atlas budgets.
        GifBitmapDecoder? decoder = null;
        DecodePatch decode = (index, output, size, _) =>
        {
            try
            {
                decoder ??= new GifBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnDemand);
                if (decoder.Frames.Count != frames.Length / 6) return 0;
                var frame = decoder.Frames[(int)index];
                if (frame.PixelWidth != frames[index * 6 + 2] || frame.PixelHeight != frames[index * 6 + 3] ||
                    (ulong)frame.PixelWidth * (uint)frame.PixelHeight * 4 != size) return 0;
                var bgra = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
                bgra.CopyPixels(Int32Rect.Empty, output, checked((int)size), frame.PixelWidth * 4);
                var p = (byte*)output;
                for (int i = 0; i < (int)size; i += 4) (p[i], p[i + 2]) = (p[i + 2], p[i]);
                return 1;
            }
            catch (Exception) { return 0; } // Never unwind a managed exception through native frames.
        };
        fixed (uint* p = frames)
        {
            int status = ns_gif_import(w, h, repeats, p, (uint)frames.Length / 6,
                Marshal.GetFunctionPointerForDelegate(decode), 0, out var owner, out var data);
            GC.KeepAlive(decode);
            try { Check(status); return data.Copy(SkinEffect.Limit); }
            finally { ns_display_release(owner); }
        }
    }
}

// WIC decodes individual patches. The same native composer used by the format tests
// handles restore-to-previous, transparency, frame skipping, delays and loop counts.
internal static class Gif
{
    internal static byte[] Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, false);
        using var input = new BinaryReader(stream);
        void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("GIF 损坏、尺寸过大或含有不支持的帧。");
        }
        void Skip(int length)
        {
            Require(length <= stream.Length - stream.Position);
            stream.Position += length;
        }
        void Palette(byte flags)
        {
            if ((flags & 128) != 0) Skip(6 << (flags & 7));
        }
        void Blocks()
        {
            int size;
            while ((size = input.ReadByte()) != 0) Skip(size);
        }
        try
        {
            var tag = input.ReadBytes(6).AsSpan();
            Require(tag.SequenceEqual("GIF89a"u8) || tag.SequenceEqual("GIF87a"u8));
            uint w = input.ReadUInt16(), h = input.ReadUInt16();
            Require(w is > 0 and <= 2048 && h is > 0 and <= 2048);
            var flags = input.ReadByte();
            Skip(2);
            Palette(flags);
            var frames = new List<uint>();
            int repeats = -1;
            uint delay = 0, disposal = 0;
            long pixels = 0;
            for (;;)
            {
                int kind = input.ReadByte();
                if (kind == 0x3b) break;
                if (kind == 0x21)
                {
                    switch (input.ReadByte())
                    {
                        case 0xf9:
                            Require(input.ReadByte() == 4);
                            uint method = ((uint)input.ReadByte() >> 2) & 7;
                            Require(method <= 3);
                            disposal = method > 1 ? method - 1 : 0;
                            delay = input.ReadUInt16();
                            Skip(1);
                            Require(input.ReadByte() == 0);
                            break;
                        case 0xff:
                            Require(input.ReadByte() == 11);
                            var app = input.ReadBytes(11).AsSpan();
                            if (app.SequenceEqual("NETSCAPE2.0"u8) || app.SequenceEqual("ANIMEXTS1.0"u8))
                            {
                                Require(input.ReadByte() == 3 && input.ReadByte() == 1);
                                repeats = input.ReadUInt16();
                            }
                            Blocks();
                            break;
                        case 0xfe: Blocks(); break;
                        default: throw new InvalidDataException("GIF 包含不支持的扩展。");
                    }
                    continue;
                }
                Require(kind == 0x2c && frames.Count < 2048 * 6);
                uint x = input.ReadUInt16(), y = input.ReadUInt16(), pw = input.ReadUInt16(), ph = input.ReadUInt16();
                pixels += (long)pw * ph;
                Require(pw > 0 && ph > 0 && x + pw <= w && y + ph <= h && pixels <= (48L << 20));
                frames.AddRange([x, y, pw, ph, delay, disposal]);
                delay = disposal = 0;
                Palette(input.ReadByte());
                Require(input.ReadByte() is >= 2 and <= 8);
                Blocks();
            }
            Require(frames.Count > 0 && stream.Position == stream.Length);
            stream.Position = 0;
            return Native.ComposeGif(w, h, repeats, frames.ToArray(), stream);
        }
        catch (EndOfStreamException ex) { throw new InvalidDataException("GIF 文件不完整。", ex); }
    }
}
