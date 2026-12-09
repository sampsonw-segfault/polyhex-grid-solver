using System.Text.Json;

namespace PolyhexGridSolver;

public sealed class CoreDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Category { get; set; } = "utility";
    public string ShortCode { get; set; } = "COR";
    public string ColorHex { get; set; } = "#88CCFF";
    public string Rarity { get; set; } = "Common";
    public bool Removable { get; set; } = true;
    public bool RequiresExterior { get; set; }
    public bool SelfPowered { get; set; }
    public int PowerOutput { get; set; }
    public int PowerRange { get; set; }
    public int PowerDraw { get; set; }
    public int ThrustPower { get; set; }
    public float ScanSpeedMult { get; set; }
    public int ProbeSlots { get; set; }
    public float YieldMult { get; set; } = 1.0f;
    public List<int[]> Cells { get; set; } = new() { new[] { 0, 0 } };
    public List<string> Capabilities { get; set; } = new();
    public string Description { get; set; } = string.Empty;
}

public sealed class ShipPresetDef
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int HexCount { get; set; }
    public int ViewAngleDeg { get; set; }
    public List<int[]> Cells { get; set; } = new();
}

/// <summary>
/// Loads and indexes data-driven polyhex module definitions and hull presets from JSON.
/// </summary>
public sealed class GridCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public Dictionary<string, CoreDef> Cores { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<ShipPresetDef> ShipPresets { get; } = new();

    public IReadOnlyList<ShipPresetDef> GetShipPresetsForSize(int hexCount) =>
        ShipPresets.Where(p => p.HexCount == hexCount).ToList();

    public static GridCatalog LoadFromDirectory(string dataDir)
    {
        var catalog = new GridCatalog();

        string coresPath = Path.Combine(dataDir, "cores.json");
        if (File.Exists(coresPath))
        {
            var cores = JsonSerializer.Deserialize<List<CoreDef>>(File.ReadAllText(coresPath), JsonOptions) ?? new();
            foreach (var c in cores)
            {
                if (!string.IsNullOrWhiteSpace(c.Id))
                {
                    catalog.Cores[c.Id] = c;
                }
            }
        }

        string presetsPath = Path.Combine(dataDir, "ship_presets.json");
        if (File.Exists(presetsPath))
        {
            var presets = JsonSerializer.Deserialize<List<ShipPresetDef>>(File.ReadAllText(presetsPath), JsonOptions) ?? new();
            catalog.ShipPresets.AddRange(presets);
        }

        return catalog;
    }
}
