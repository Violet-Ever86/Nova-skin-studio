using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32.SafeHandles;

namespace NovaStudio;

internal static unsafe partial class Native
{
    private const string Library = "nova_studio.dll";
    private const int DigestLength = 64;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static readonly UTF8Encoding Utf8 = new(false, true);

    private sealed class ProjectHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ProjectHandle() : base(true) { }
        protected override bool ReleaseHandle()
        {
            ns_release(handle);
            return true;
        }
    }

    private sealed class ImageHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ImageHandle() : base(true) { }
        protected override bool ReleaseHandle()
        {
            ns_image_release(handle);
            return true;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Bytes
    {
        public byte* Data;
        public ulong Size;

        public readonly byte[] Copy(ulong limit)
        {
            if (Data == null || Size == 0 || Size > limit)
                throw new InvalidDataException("工坊组件返回的数据长度无效。");
            return new ReadOnlySpan<byte>(Data, checked((int)Size)).ToArray();
        }
    }

    [LibraryImport(Library)] private static partial uint ns_abi_version();
    [LibraryImport(Library)] private static partial byte* ns_last_error(out ulong size);
    [LibraryImport(Library)] private static partial int ns_sha256(byte* data, ulong size, byte* digest);
    [LibraryImport(Library)] private static partial int ns_create(byte* json, ulong size, Bytes* assets, uint count, out ProjectHandle project);
    [LibraryImport(Library)] private static partial int ns_open(byte* path, ulong size, out ProjectHandle project);
    [LibraryImport(Library)] private static partial int ns_save(ProjectHandle project, byte* path, ulong size);
    [LibraryImport(Library)] private static partial int ns_export(ProjectHandle project, byte* path, ulong size, uint images);
    [LibraryImport(Library)] private static partial void ns_release(nint project);
    [LibraryImport(Library)] private static partial int ns_json(ProjectHandle project, out Bytes json);
    [LibraryImport(Library)] private static partial int ns_asset(ProjectHandle project, byte* digest, ulong size, out Bytes data);
    [LibraryImport(Library)] private static partial int ns_pixels(byte* data, ulong size, uint* corner, out ImageHandle image);
    [LibraryImport(Library)] private static partial int ns_sample_size(uint* region, int side, int radius, uint mirror, uint* output);
    [LibraryImport(Library)] private static partial int ns_sample(byte* data, ulong size, uint* region, int side, int radius, uint mirror, out ImageHandle image);
    [LibraryImport(Library)] private static partial int ns_image_view(ImageHandle image, out uint width, out uint height, out Bytes rgba);
    [LibraryImport(Library)] private static partial void ns_image_release(nint image);
    [LibraryImport(Library)] private static partial int ns_frame_plan(double* input, double* output);
    [LibraryImport(Library)] private static partial int ns_layer_plan(double* input, double* output);

    private static void CheckAbi()
    {
        try
        {
            if (ns_abi_version() != 4)
                throw new InvalidDataException("工坊组件版本不匹配，请使用随应用提供的 nova_studio.dll。");
        }
        catch (Exception ex) when (ex is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException)
        {
            throw new InvalidDataException("无法加载工坊组件，请检查应用目录中的 x64 版 nova_studio.dll。", ex);
        }
    }

    private static void Check(int status)
    {
        if (status == 0) return;
        var error = ns_last_error(out ulong size);
        string detail = error == null ? "" : Utf8.GetString(error, checked((int)size));
        string message = status switch
        {
            1 => "工程或素材格式有误",
            2 => "工程或素材超出限制",
            3 => "文件读写失败",
            4 => "暂不支持此格式或版本",
            5 => "工程与素材校验失败",
            6 => "参数无效",
            _ => "工坊组件内部错误"
        };
        throw new InvalidDataException($"{message}。{detail}");
    }

    public static Document Open(string path)
    {
        CheckAbi();
        byte[] name = Utf8.GetBytes(path);
        fixed (byte* p = name)
        {
            Check(ns_open(p, (ulong)name.Length, out var project));
            using (project)
            {
                Check(ns_json(project, out var json));
                var doc = JsonSerializer.Deserialize<Document>(json.Copy(1 << 20), Json)
                          ?? throw new InvalidDataException("工程内容为空。");
                foreach (string hash in doc.References())
                {
                    byte[] key = Utf8.GetBytes(hash);
                    fixed (byte* digest = key)
                    {
                        Check(ns_asset(project, digest, (ulong)key.Length, out var asset));
                        doc.Assets.Add(hash, asset.Copy(16 << 20));
                    }
                }
                return doc;
            }
        }
    }

    private static ProjectHandle Create(Document doc)
    {
        CheckAbi();
        if (doc.Assets.Count > 128) throw new InvalidDataException("工程最多可包含 128 份原图。");
        if (!doc.References().SetEquals(doc.Assets.Keys))
            throw new InvalidDataException("工程中有缺失或未使用的原图。");
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(doc, Json);
        var pins = new GCHandle[doc.Assets.Count];
        var inputs = new Bytes[pins.Length];
        try
        {
            // The native snapshot owns its copies as soon as ns_create returns.
            int i = 0;
            foreach (var data in doc.Assets.Values)
            {
                pins[i] = GCHandle.Alloc(data, GCHandleType.Pinned);
                inputs[i] = new Bytes { Data = (byte*)pins[i].AddrOfPinnedObject(), Size = (ulong)data.Length };
                ++i;
            }
            fixed (byte* p = json)
            fixed (Bytes* assets = inputs)
            {
                Check(ns_create(p, (ulong)json.Length, assets, (uint)inputs.Length, out var project));
                return project;
            }
        }
        finally
        {
            foreach (var pin in pins)
                if (pin.IsAllocated) pin.Free();
        }
    }

    public static void Validate(Document doc)
    {
        using var project = Create(doc);
    }

    public static void Save(Document doc, string path)
    {
        using var project = Create(doc);
        byte[] name = Utf8.GetBytes(path);
        fixed (byte* p = name)
            Check(ns_save(project, p, (ulong)name.Length));
    }

    public static void Export(Document doc, string path, bool images, bool creditSource = false)
    {
        var copy = creditSource ? doc : doc with { Source = "" };
        using var project = Create(copy);
        byte[] name = Utf8.GetBytes(path);
        fixed (byte* p = name)
            Check(ns_export(project, p, (ulong)name.Length, images ? 1u : 0u));
    }

    public static string Digest(byte[] data)
    {
        CheckAbi();
        byte* hex = stackalloc byte[DigestLength];
        fixed (byte* p = data)
            Check(ns_sha256(p, (ulong)data.Length, hex));
        return Encoding.ASCII.GetString(hex, DigestLength);
    }

    private static void CheckRegion(int[] region)
    {
        if (region is not { Length: 4 } || region[0] < 0 || region[1] < 0 || region[2] <= 0 || region[3] <= 0)
            throw new InvalidDataException("取样框需包含非负坐标和正数宽高。");
    }

    public static (int Width, int Height, int DX, int DY) SampleSize(int[] corner, Sampling sampling)
    {
        CheckAbi();
        CheckRegion(corner);
        uint* output = stackalloc uint[4];
        fixed (int* rect = corner)
            Check(ns_sample_size((uint*)rect, sampling.Side, sampling.Radius, sampling.Mirror ? 1u : 0u, output));
        return checked(((int)output[0], (int)output[1], (int)output[2], (int)output[3]));
    }

    public static BitmapSource Sample(byte[] data, int[] corner, Sampling sampling)
    {
        CheckAbi();
        CheckRegion(corner);
        ImageHandle image;
        fixed (byte* p = data)
        fixed (int* rect = corner)
            Check(ns_sample(p, (ulong)data.Length, (uint*)rect, sampling.Side, sampling.Radius,
                            sampling.Mirror ? 1u : 0u, out image));
        return ReadBitmap(image, out _);
    }

    public static BitmapSource Pixels(byte[] data, int[]? corner = null) => Pixels(data, out _, corner);

    public static BitmapSource Pixels(byte[] data, out byte maxAlpha, int[]? corner = null)
    {
        CheckAbi();
        if (corner != null) CheckRegion(corner);
        ImageHandle image;
        fixed (byte* p = data)
        fixed (int* rect = corner)
            Check(ns_pixels(p, (ulong)data.Length, (uint*)rect, out image));
        return ReadBitmap(image, out maxAlpha);
    }

    private static BitmapSource ReadBitmap(ImageHandle image, out byte maxAlpha)
    {
        using (image)
        {
            Check(ns_image_view(image, out uint width, out uint height, out var rgba));
            if (width is 0 or > 8192 || height is 0 or > 8192 || rgba.Size != (ulong)width * height * 4)
                throw new InvalidDataException("工坊组件返回的图片尺寸无效。");
            byte[] bgra = rgba.Copy(64 << 20);
            maxAlpha = 0;
            for (int i = 0; i < bgra.Length; i += 4)
            {
                maxAlpha = Math.Max(maxAlpha, bgra[i + 3]);
                (bgra[i], bgra[i + 2]) = (bgra[i + 2], bgra[i]);
            }
            var bitmap = BitmapSource.Create((int)width, (int)height, 96, 96, PixelFormats.Bgra32,
                                             null, bgra, (int)width * 4);
            bitmap.Freeze();
            return bitmap;
        }
    }

    public static double[] FramePlan(params double[] input)
    {
        CheckAbi();
        if (input.Length != 14) throw new InvalidDataException("框体布局需要 14 个数值。");
        var output = new double[8];
        fixed (double* p = input, q = output)
            Check(ns_frame_plan(p, q));
        return output;
    }

    public static double[] LayerPlan(params double[] input)
    {
        CheckAbi();
        if (input.Length != 12) throw new InvalidDataException("图层布局需要 12 个数值。");
        var output = new double[4];
        fixed (double* p = input, q = output)
            Check(ns_layer_plan(p, q));
        return output;
    }
}
