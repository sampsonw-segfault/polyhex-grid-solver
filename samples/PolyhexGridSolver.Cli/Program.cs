using PolyhexGridSolver;

var dataDir = Path.Combine(AppContext.BaseDirectory, "data");
var catalog = GridCatalog.LoadFromDirectory(dataDir);
var grid = ShipGridEngine.CreateStarterGrid(catalog);

Console.WriteLine($"=== Polyhex Grid Solver CLI ===");
Console.WriteLine($"Loaded {catalog.Cores.Count} core defs and {catalog.ShipPresets.Count} hull presets.");
PrintStats("Starter 15-Hex Frame", grid, catalog);

Console.WriteLine();
Console.WriteLine("Cycling through next hull preset (auto-fitting installed modules)...");
ShipGridEngine.TryCycleHullPreset(grid, catalog, presetIndex: null, out string cycleSummary);
Console.WriteLine($"  {cycleSummary}");
PrintStats($"Preset: {grid.ActivePresetId}", grid, catalog);

Console.WriteLine();
Console.WriteLine("Exported normalized preset JSON (preview):");
string json = ShipGridEngine.ExportHullPresetJson(grid, grid.PreferredViewAngleDeg);
Console.WriteLine(string.Join(Environment.NewLine, json.Split('\n').Take(14)));

static void PrintStats(string label, HullGridState grid, GridCatalog catalog)
{
    var s = grid.Stats;
    Console.WriteLine($"[{label}]");
    Console.WriteLine($"  Hull Hexes : {s.HullHexCount} (HP {s.MaxHp}, Mass {s.TotalMass:0.0})");
    Console.WriteLine($"  Power      : {s.TotalPowerDemand}/{s.TotalPowerGenerated} MW across {s.PowerClusters.Count} cluster(s)");
    foreach (var cl in s.PowerClusters)
    {
        Console.WriteLine($"    Cluster #{cl.ClusterId}: {cl.CoreInstanceIds.Count} cores, bonus {cl.AdjacencyBonusMult:0.00}x, range {cl.EffectiveRange}, output {cl.UsedPower}/{cl.EffectiveOutput} MW");
    }
    Console.WriteLine($"  Propulsion : heading {HexCoord.ThrustHeadingNames[s.DominantThrustHeading]}, thrust {s.DominantThrustPower}, aligned {s.AlignedEngineCount}, off-axis {s.OffAxisEngineCount}, speed {s.ComputedSpeedSlotsPerSec:0.00}");
    foreach (var (instId, mask) in s.EngineOpenHeadingsMap.OrderBy(kv => kv.Key))
    {
        Console.WriteLine($"    Engine {instId}: open arcs = {ShipGridEngine.FormatOpenThrustSummary(mask)}");
    }
    Console.WriteLine($"  Capabilities: Survey={s.SurveyScanSpeedMult:0.0}x, MiningSlots={s.PoweredMiningProbeSlots}, ExtractionSlots={s.PoweredExtractionProbeSlots}, Synthesis={s.PoweredSynthesisCoreCount}, Terraforming={s.PoweredTerraformingCoreCount}");
}
