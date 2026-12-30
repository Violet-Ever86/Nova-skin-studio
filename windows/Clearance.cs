using System.IO;
using System.Windows.Media.Imaging;

namespace NovaStudio;

// Only a fixed anchor gives a constant intrusion as the frame resizes.
// The saved insets remain authoritative until a user edits the artwork.
internal static class Clearance
{
    internal static readonly string[] Sides = ["left", "top", "right", "bottom"];

    internal static bool Supports(LayerData l, string edge)
    {
        if (edge == "none" || edge == l.Side) return true;
        if (l.Align == "center" || l.Distributed) return false;
        bool start = l.Align == "start";
        return edge == (l.Side is "left" or "right" ? start ? "top" : "bottom" : start ? "left" : "right");
    }

    internal static int[] Required(Document doc, Func<string, BitmapSource> original)
    {
        int[] result = new int[4];
        foreach (var layer in doc.Layers)
        {
            if (layer.Avoid == "none" || layer.Opacity <= 0 || !Supports(layer, layer.Avoid)) continue;
            var image = original(layer.Asset);
            var box = Native.LayerPlan(0, 0, 1, 1, image.PixelWidth, image.PixelHeight,
                layer.Angle, layer.Scale, 0, 0, 0, 0);
            double width = Math.Ceiling(box[2]);
            double height = layer.Angle % 360 == 0 ? width * image.PixelHeight / image.PixelWidth : Math.Ceiling(box[3]);
            double x = Math.Round(layer.X, MidpointRounding.AwayFromZero);
            double y = Math.Round(layer.Y, MidpointRounding.AwayFromZero);
            double intrusion = layer.Avoid switch
            {
                "left" => width + x, "right" => width - x, "top" => height + y, _ => height - y
            };
            int edge = Array.IndexOf(Sides, layer.Avoid);
            result[edge] = Math.Max(result[edge], (int)Math.Ceiling(intrusion + 2 - doc.Style.Edge));
        }
        return result;
    }

    internal static int[] Resolve(Document doc, Func<string, BitmapSource> original)
    {
        int[] pad = (doc.Frame ?? doc.Frameless)?.Padding ?? [0, 0, 0, 0];
        if (!doc.HasImages || doc.Layers.All(l => l.Avoid == "none")) return pad;
        return Required(doc, original).Zip(pad, Math.Max).ToArray();
    }

    public static Document ForExport(Document doc)
    {
        if (!doc.HasImages || doc.Layers.All(l => l.Avoid == "none")) return doc;
        var pad = Resolve(doc, key => Native.Pixels(doc.Assets[key]));
        if (pad.Any(n => n > 256))
            throw new InvalidDataException("自动避让需要的留白超过 256。请缩小或外移装饰，或改为手动留白。");
        return doc.Frame == null
            ? doc with { Frameless = (doc.Frameless ?? new FrameData()) with { Padding = pad } }
            : doc with { Frame = doc.Frame with { Padding = pad } };
    }
}
