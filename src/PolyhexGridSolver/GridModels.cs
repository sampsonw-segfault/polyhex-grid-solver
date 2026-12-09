namespace PolyhexGridSolver;

public sealed class InstalledCoreInstance
{
    public string InstanceId { get; set; } = string.Empty;
    public string CoreId { get; set; } = string.Empty;
    public HexCoord Origin { get; set; }
    public int RotationStep { get; set; }
}

public sealed class GridInventory
{
    public Dictionary<string, int> Items { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<string> UninstalledCores { get; } = new();

    public int GetItemCount(string itemId) => Items.GetValueOrDefault(itemId);

    public void AddItem(string itemId, int amount)
    {
        if (amount <= 0) return;
        Items[itemId] = Items.GetValueOrDefault(itemId) + amount;
    }

    public bool TryConsumeItem(string itemId, int amount)
    {
        if (amount <= 0) return true;
        int have = Items.GetValueOrDefault(itemId);
        if (have < amount) return false;
        if (have == amount) Items.Remove(itemId);
        else Items[itemId] = have - amount;
        return true;
    }
}

public sealed record PowerClusterInfo(
    int ClusterId,
    IReadOnlyList<string> CoreInstanceIds,
    IReadOnlyList<HexCoord> SourceHexes,
    int BaseOutput,
    float AdjacencyBonusMult,
    int EffectiveOutput,
    int EffectiveRange,
    int UsedPower,
    bool IsOverloaded);

public sealed class ShipComputedStats
{
    public int HullHexCount { get; init; }
    public int MaxHp { get; init; }
    public float TotalMass { get; init; }
    public int TotalPowerGenerated { get; init; }
    public int TotalPowerDemand { get; init; }
    public Dictionary<string, bool> CorePoweredMap { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<HexCoord> PoweredHexes { get; init; } = new();
    public List<PowerClusterInfo> PowerClusters { get; init; } = new();
    public List<(HexCoord A, HexCoord B)> PowerClusterLinks { get; init; } = new();
    public int DominantThrustHeading { get; init; } = HexCoord.DefaultThrustHeading;
    public Dictionary<string, bool[]> EngineOpenHeadingsMap { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public int DominantThrustPower { get; init; }
    public int AlignedEngineCount { get; init; }
    public int OffAxisEngineCount { get; init; }
    public float ComputedSpeedSlotsPerSec { get; init; }
    public bool CanMove { get; init; }
    public bool HasPoweredSurveyCore { get; init; }
    public float SurveyScanSpeedMult { get; init; }
    public int PoweredMiningProbeSlots { get; init; }
    public int PoweredExtractionProbeSlots { get; init; }
    public float MiningYieldMult { get; init; } = 1.0f;
    public float ExtractionYieldMult { get; init; } = 1.0f;
    public bool HasPoweredSynthesisCore { get; init; }
    public int PoweredSynthesisCoreCount { get; init; }
    public bool HasPoweredTerraformingCore { get; init; }
    public int PoweredTerraformingCoreCount { get; init; }
}

public sealed class HullGridState
{
    public string Name { get; set; } = "ModularHull-01";
    public float InSystemSpeedSlotsPerSec { get; set; } = 1.8f;

    public HashSet<HexCoord> HullHexes { get; } = new();
    public List<InstalledCoreInstance> InstalledCores { get; } = new();
    public GridInventory Inventory { get; } = new();
    public ShipComputedStats Stats { get; set; } = new();
    public int PreferredViewAngleDeg { get; set; }
    public string? ActivePresetId { get; set; }
    public int NextCoreInstanceSeq { get; set; } = 10;
}
