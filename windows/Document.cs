using System.Text.Json.Serialization;

namespace NovaStudio;

// Undo history shares immutable originals. Replace collections when editing a snapshot.
internal sealed record DesignParent(string Id, string Revision);

internal sealed record Document
{
    public int SchemaVersion { get; init; } = 1;
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public ulong Revision { get; init; } = 1;
    public string Title { get; init; } = "未命名皮肤";
    public string Author { get; init; } = "";
    public string Source { get; init; } = "";
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DesignParent? Parent { get; init; }
    public string License { get; init; } = "";
    public StyleData Style { get; init; } = new();
    public FrameData? Frame { get; init; }
    public LayerData[] Layers { get; init; } = [];

    // Keep v1 documents byte-compatible with the community design schema.
    [JsonIgnore] public int SkinVersion { get; init; } = 1;
    [JsonPropertyName("skinVersion"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? StoredSkinVersion
    {
        get => SkinVersion == 1 ? null : SkinVersion;
        init => SkinVersion = value ?? 1;
    }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public FrameData? Frameless { get; init; } // v2 frame geometry without a backing image.
    [JsonIgnore] public Dictionary<string, ComponentData> Components { get; init; } = new(StringComparer.Ordinal);
    [JsonPropertyName("components"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, ComponentData>? StoredComponents
    {
        get => Components.Count == 0 ? null : Components;
        init => Components = value ?? new(StringComparer.Ordinal);
    }
    public static readonly string[] ComponentKeys = ["preedit_skin", "candidates_skin", "chip_skin",
        "chip_blue_skin", "chip_purple_skin", "chip_orange_skin", "chip_green_skin", "chip_focus_skin"];
    [JsonIgnore] public bool HasImages => Frame != null || Components.Count > 0;
    [JsonIgnore] public bool UsesSkinV2 => SkinVersion == 2 || Components.Count > 0;
    [JsonIgnore] public bool UsesV2 => UsesSkinV2 || Style.Panel != new PanelOptions() ||
        Style.Colors.ContainsKey("chip_border") || Style.Colors.ContainsKey("card_border");

    [JsonIgnore]
    public Dictionary<string, byte[]> Assets { get; init; } = new(StringComparer.Ordinal);

    [JsonIgnore]
    public string? Readme { get; init; } // null keeps the generated text in sync with the theme.

    [JsonIgnore]
    public PluginOrigin? Origin { get; init; }

    [JsonIgnore] public SkinEffect? Motion { get; init; }
    [JsonIgnore] public SkinEffect? FocusDecoration { get; init; }
    [JsonIgnore] public StageEffect? Stage { get; init; }
    [JsonIgnore] public bool HasPlayback => Motion != null || FocusDecoration != null;
    [JsonIgnore] public bool HasEffects => HasPlayback || Stage != null;
    [JsonIgnore] public EditState Local { get; init; } = new();

    public HashSet<string> References()
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (Frame != null) names.Add(Frame.Asset);
        foreach (var component in Components.Values) names.Add(component.Asset);
        foreach (var layer in Layers) names.Add(layer.Asset);
        return names;
    }

    public Document Pruned()
    {
        var names = References();
        return this with
        {
            Assets = Assets.Where(pair => names.Contains(pair.Key))
                           .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
        };
    }
}

internal sealed record ThemeFont(string Face = "", string Mono = "", double Size = 15, string Latin = "")
{
    // The Web JSON reader binds constructor arguments by CLR member name.
    // Only StoredPreeditFace participates in JSON, so keep this out of the constructor.
    [JsonIgnore] public string PreeditFace { get; init; } = "";

    // Leave old projects and themes unchanged until the author overrides the input font.
    [JsonPropertyName("preeditFace"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StoredPreeditFace
    {
        get => PreeditFace.Length == 0 ? null : PreeditFace;
        init => PreeditFace = value ?? "";
    }
}

internal sealed record InputRows(double Size = 0, double Gap = 6, bool Fixed = false);
internal sealed record Elements(string Backdrop = "auto", string Connector = "bar", string Branch = "rounded",
    string Divider = "none", string Separator = "space", string SelectedChar = "underline", string PreviewAlt = "solid");

internal sealed record ComponentData(string Asset, int[] Slice, int[] Padding, int Opacity = 100);

// Omitting item_gap preserves the compact legacy list. Explicitly setting 3 is different.
internal sealed record PanelOptions(string Mode = "segmented", string CandidateDirection = "vertical",
    int? ItemGap = null, string CandidateContainer = "pills", string Highlight = "fill",
    string LabelFormat = "plain", double ChipBorder = 0, string ChipFill = "solid", double CardBorder = 0);

internal sealed record StyleData
{
    [JsonIgnore] public PanelOptions Panel { get; init; } = new();
    [JsonPropertyName("panel"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PanelOptions? StoredPanel
    {
        get => Panel == new PanelOptions() ? null : Panel;
        init => Panel = value ?? new();
    }
    [JsonIgnore] public InputRows Rows { get; init; } = new();
    [JsonIgnore] public Elements Elements { get; init; } = new();
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ThemeFont? Font { get; init; }
    [JsonIgnore] public double ColumnGap { get; init; } = 12;
    [JsonIgnore] public double CardRadius { get; init; } = 10;
    [JsonIgnore] public double RowHeight { get; init; } = 1.5;
    [JsonIgnore] public double ChipHeight { get; init; } = 1.6;
    [JsonIgnore] public double ChipRadius { get; init; } = 6;
    public object Options => new
    {
        PreeditSize = Rows.Size, PreeditGap = Rows.Gap, PreeditPosition = Rows.Fixed ? "top" : "auto",
        ColumnGap, CardRadius, RowHeight, ChipHeight, ChipRadius, Elements.Backdrop, Elements.Connector,
        Elements.Branch, Elements.Divider, Elements.Separator, Elements.SelectedChar, Elements.PreviewAlt
    };
    public string Appearance { get; init; } = "dark";
    public Dictionary<string, string> Colors { get; init; } = new(StringComparer.Ordinal);
    public int Edge { get; init; } = 10;
    public int ChipPadding { get; init; } = 8;
}

internal sealed record Sampling(int Side = 4, int Radius = 0, bool Mirror = true);

internal sealed record FrameData
{
    public string Asset { get; init; } = "";
    public int[] Corner { get; init; } = new int[4];
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Sampling? Sampling { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int[]? Slice { get; init; }
    [JsonIgnore]
    public Sampling Recipe => Sampling ?? new();
    public int[] Padding { get; init; } = new int[4];

    // Redistribute opposite insets. Only expand the frame when there is no
    // space left on the trailing side. The v1 file still stores four insets.
    public double Offset(int axis) => (Padding[axis] - Padding[axis + 2]) * 0.5;

    public FrameData MoveContent(int axis, double offset)
    {
        int bias = (int)Math.Round(2 * offset);
        int sum = Math.Clamp(Padding[axis] + Padding[axis + 2], Math.Abs(bias), 512 - Math.Abs(bias));
        if ((sum + bias) % 2 != 0) ++sum;
        int[] p = [..Padding];
        p[axis] = (sum + bias) / 2;
        p[axis + 2] = (sum - bias) / 2;
        return this with { Padding = p };
    }
    public int MinWidth { get; init; }
    public int Height { get; init; }
    public string Layout { get; init; } = "classic";
}

internal sealed record LayerData
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public string Asset { get; init; } = "";
    [JsonIgnore] public bool Mirrored { get; init; }
    public string Avoid { get; init; } = "none";
    public string Plane { get; init; } = "foreground";
    public string Side { get; init; } = "right";
    public string Align { get; init; } = "center";
    public int Spacing { get; init; } = 64;
    public int Count { get; init; } = 3;
    [JsonIgnore] public bool Distributed => Align is "repeat" or "space-between" or "stretch";
    public double X { get; init; }
    public double Y { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int OriginalWidth { get; init; }
    public double Angle { get; init; }
    public double Scale { get; init; } = 1;
    public double Opacity { get; init; } = 1;
}
