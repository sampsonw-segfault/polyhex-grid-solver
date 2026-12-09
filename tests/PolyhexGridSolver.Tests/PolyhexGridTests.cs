using System.Numerics;
using PolyhexGridSolver;

namespace PolyhexGridSolver.Tests;

public class PolyhexGridTests
{
    private static GridCatalog LoadCatalog() =>
        GridCatalog.LoadFromDirectory(Path.Combine(AppContext.BaseDirectory, "data"));

    private static (HullGridState Grid, GridCatalog Catalog) CreateStarter()
    {
        var catalog = LoadCatalog();
        var grid = ShipGridEngine.CreateStarterGrid(catalog);
        return (grid, catalog);
    }

    [Fact]
    public void CommandCoreIsSelfPoweredAndUnremovableButMovable()
    {
        var (grid, catalog) = CreateStarter();
        int startSpare = grid.Inventory.GetItemCount("hull_hex");
        var cmdCore = grid.InstalledCores.Single(c => c.CoreId == "command_core_mk1");
        Assert.Equal(HexCoord.Zero, cmdCore.Origin);
        Assert.True(grid.Stats.CorePoweredMap[cmdCore.InstanceId]);

        // Uninstalling or removing the hull hex underneath Command Core is strictly forbidden
        int beforeCount = grid.InstalledCores.Count;
        Assert.False(ShipGridEngine.TryUninstallCore(grid, catalog, cmdCore.InstanceId, out _));
        Assert.Equal(beforeCount, grid.InstalledCores.Count);
        Assert.False(ShipGridEngine.CanRemoveHullHex(grid, catalog, HexCoord.Zero, out _));

        // Uninstall a 1-hex utility core to create an empty tile, then relocate Command Core onto it
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_syn_9", out _));
        int afterUninstallCount = grid.InstalledCores.Count;
        Assert.True(ShipGridEngine.TryMoveCore(grid, catalog, cmdCore.InstanceId, new HexCoord(2, -1), 0, out _));
        Assert.Equal(new HexCoord(2, -1), cmdCore.Origin);
        Assert.True(grid.Stats.CorePoweredMap[cmdCore.InstanceId]);
        Assert.False(ShipGridEngine.TryUninstallCore(grid, catalog, cmdCore.InstanceId, out _));
        Assert.Equal(afterUninstallCount, grid.InstalledCores.Count);
        Assert.False(ShipGridEngine.CanRemoveHullHex(grid, catalog, new HexCoord(2, -1), out _));
        Assert.True(ShipGridEngine.CanRemoveHullHex(grid, catalog, HexCoord.Zero, out _));

        // Swap Command Core atomically with 1-hex Survey Core at (-1, 2)
        var surveyCore = grid.InstalledCores.Single(c => c.CoreId == "survey_core_mk1");
        var prevSurveyOrigin = surveyCore.Origin;
        Assert.True(ShipGridEngine.TryMoveCore(grid, catalog, cmdCore.InstanceId, prevSurveyOrigin, 0, out _));
        Assert.Equal(prevSurveyOrigin, cmdCore.Origin);
        Assert.Equal(new HexCoord(2, -1), surveyCore.Origin);

        // Move Command Core together with its hull hex to a valid perimeter slot (0, 2)
        Assert.True(ShipGridEngine.TryMoveHullHex(grid, catalog, cmdCore.Origin, new HexCoord(0, 2), out _));
        Assert.DoesNotContain(prevSurveyOrigin, grid.HullHexes);
        Assert.Contains(new HexCoord(0, 2), grid.HullHexes);
        Assert.Equal(new HexCoord(0, 2), cmdCore.Origin);
        Assert.Equal(15, grid.HullHexes.Count);
        Assert.Equal(startSpare, grid.Inventory.GetItemCount("hull_hex"));

        // Still cannot be uninstalled after moving
        Assert.False(ShipGridEngine.TryUninstallCore(grid, catalog, cmdCore.InstanceId, out _));
        Assert.Equal(afterUninstallCount, grid.InstalledCores.Count);

        // Applying an Auto-Configure preset re-anchors Command Core cleanly at (0, 0)
        Assert.True(ShipGridEngine.TryCycleHullPreset(grid, catalog, 0, out _));
        Assert.Equal(HexCoord.Zero, cmdCore.Origin);
        Assert.Contains(cmdCore.Origin, grid.HullHexes);
    }

    [Fact]
    public void StarterGridUsesLargeDefaultPresetWithAllMk1ModulesFunctional()
    {
        var (grid, catalog) = CreateStarter();

        Assert.Equal("ship_15_3", grid.ActivePresetId);
        Assert.Equal(30, grid.PreferredViewAngleDeg);
        Assert.Equal(15, grid.HullHexes.Count);
        Assert.Equal(30, grid.Inventory.GetItemCount("hull_hex"));
        Assert.Equal(45, grid.HullHexes.Count + grid.Inventory.GetItemCount("hull_hex"));

        var preset = catalog.ShipPresets.Single(p => p.Id == "ship_15_3");
        var presetSet = preset.Cells.Select(c => new HexCoord(c[0], c[1])).ToHashSet();
        Assert.Equal(presetSet, grid.HullHexes);
        Assert.Equal(15, ShipGridEngine.BuildOccupancyMap(grid, catalog).Count);

        // Every Mk.I core definition in data/cores.json is installed and powered
        var allMk1CoreIds = catalog.Cores.Keys
            .Where(id => id.EndsWith("_mk1", StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.Equal(8, allMk1CoreIds.Count);
        foreach (string mk1Id in allMk1CoreIds)
        {
            Assert.Contains(grid.InstalledCores, c => string.Equals(c.CoreId, mk1Id, StringComparison.OrdinalIgnoreCase));
        }
        Assert.All(grid.InstalledCores, c => Assert.True(grid.Stats.CorePoweredMap[c.InstanceId]));

        // Power cluster: 4 adjacent Power Core Mk.I -> 35 MW output, range 3, 18 MW demand
        Assert.Single(grid.Stats.PowerClusters);
        Assert.Equal(35, grid.Stats.TotalPowerGenerated);
        Assert.Equal(18, grid.Stats.TotalPowerDemand);
        Assert.Equal(3, grid.Stats.PowerClusters[0].EffectiveRange);

        // All core capabilities are functional
        int expectedStern = ShipGridEngine.GetSternThrustHeading(30);
        Assert.True(grid.Stats.CanMove);
        Assert.Equal(expectedStern, grid.Stats.DominantThrustHeading);
        Assert.Equal(2, grid.Stats.DominantThrustHeading); // 60 deg SSE (propels NNW/upward at 30 deg Pointy-Top)
        Assert.Equal(36, grid.Stats.DominantThrustPower);
        Assert.Equal(3, grid.Stats.AlignedEngineCount);
        Assert.Equal(0, grid.Stats.OffAxisEngineCount);
        Assert.True(grid.Stats.HasPoweredSurveyCore);
        Assert.Equal(1.0f, grid.Stats.SurveyScanSpeedMult, 2);
        Assert.Equal(1, grid.Stats.PoweredMiningProbeSlots);
        Assert.Equal(1, grid.Stats.PoweredExtractionProbeSlots);
        Assert.True(grid.Stats.HasPoweredSynthesisCore);
        Assert.Equal(1, grid.Stats.PoweredSynthesisCoreCount);
        Assert.True(grid.Stats.HasPoweredTerraformingCore);
        Assert.Equal(1, grid.Stats.PoweredTerraformingCoreCount);
    }

    [Fact]
    public void PowerCoreRangeAndClusterScalingRewardAdjacentAndLargeReactors()
    {
        var (grid, catalog) = CreateStarter();

        // Starter frame has 4 adjacent 1-hex Power Core Mk.I in 1 cluster -> +45% (35 MW), range 3
        Assert.Single(grid.Stats.PowerClusters);
        Assert.Equal(35, grid.Stats.PowerClusters[0].EffectiveOutput);
        Assert.Equal(3, grid.Stats.PowerClusters[0].EffectiveRange);

        // Uninstall 3 power cores to verify 1-core baseline (6 MW, range 1)
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_pwr_2", out _));
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_pwr_3", out _));
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_pwr_4", out _));
        Assert.Single(grid.Stats.PowerClusters);
        Assert.Equal(6, grid.Stats.PowerClusters[0].EffectiveOutput);
        Assert.Equal(1, grid.Stats.PowerClusters[0].EffectiveRange);

        // Reinstall 2nd adjacent Power Core -> +15% (14 MW), range 2
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "power_core_mk1", new HexCoord(0, 1), 0, out _));
        Assert.Single(grid.Stats.PowerClusters);
        Assert.Equal(14, grid.Stats.PowerClusters[0].EffectiveOutput);
        Assert.Equal(2, grid.Stats.PowerClusters[0].EffectiveRange);

        // Reinstall 3rd adjacent Power Core -> +30% (23 MW), range 3
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "power_core_mk1", new HexCoord(1, 0), 0, out _));
        Assert.Single(grid.Stats.PowerClusters);
        Assert.Equal(23, grid.Stats.PowerClusters[0].EffectiveOutput);
        Assert.Equal(3, grid.Stats.PowerClusters[0].EffectiveRange);

        // Compare against rare 3-hex Tri-Cell Power Core Mk.II (30 MW, range 3) -> outperforms 3 separate 1-hex cores
        var triDef = catalog.Cores["power_core_mk2_tri"];
        Assert.True(triDef.PowerOutput > grid.Stats.PowerClusters[0].EffectiveOutput);
        Assert.Equal(3, triDef.PowerRange);
    }

    [Fact]
    public void EngineCoresEnforceExteriorFacesDominantAxisWithoutCancelingAndGateMovement()
    {
        var (grid, catalog) = CreateStarter();
        int sternHeading = ShipGridEngine.GetSternThrustHeading(grid.PreferredViewAngleDeg);

        // Starter frame has 3 aligned stern engines (36 thrust on stern heading 2)
        Assert.Equal(36, grid.Stats.DominantThrustPower);
        Assert.Equal(sternHeading, grid.Stats.DominantThrustHeading);
        Assert.Equal(3, grid.Stats.AlignedEngineCount);
        Assert.Equal(0, grid.Stats.OffAxisEngineCount);

        // Free forward prow and mount an opposing North nose engine at (-1, -1): its open arc is NW..NE (disjoint from stern)
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_trm_12", out _));
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "engine_core_mk1", new HexCoord(-1, -1), 0, out _));
        // Off-axis engine must NOT cancel out the dominant stern thrust
        Assert.Equal(36, grid.Stats.DominantThrustPower);
        Assert.Equal(sternHeading, grid.Stats.DominantThrustHeading);
        Assert.True(grid.Stats.CanMove);
        Assert.Equal(1, grid.Stats.OffAxisEngineCount);

        // Attach (0, 2) with open SSE stern heading (2) and install another aligned engine -> 48 thrust, 4 aligned
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(0, 2), out _));
        grid.Inventory.UninstalledCores.Add("engine_core_mk1");
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "engine_core_mk1", new HexCoord(0, 2), 0, out _));
        Assert.Equal(48, grid.Stats.DominantThrustPower);
        Assert.Equal(4, grid.Stats.AlignedEngineCount);
        Assert.Equal(1, grid.Stats.OffAxisEngineCount);

        // Uninstall all engines -> CanMove becomes false
        foreach (var engId in grid.InstalledCores.Where(c => c.CoreId == "engine_core_mk1").Select(c => c.InstanceId).ToList())
        {
            Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, engId, out _));
        }

        Assert.False(grid.Stats.CanMove);
        Assert.Equal(0, grid.Stats.DominantThrustPower);
        Assert.Equal(0f, grid.Stats.ComputedSpeedSlotsPerSec);
    }

    [Fact]
    public void HullHexRulesPreventBlockingExteriorCoresAndDynamicallyNarrowThrustArc()
    {
        var (grid, catalog) = CreateStarter();
        float initialSpeed = grid.Stats.ComputedSpeedSlotsPerSec;
        int initialHp = grid.Stats.MaxHp;
        Assert.Equal(7, grid.Stats.EngineOpenHeadingsMap["core_eng_6"].Count(b => b));

        // (-3, 4) touches only exterior Engine Core (-2, 3) -> must be blocked
        Assert.False(ShipGridEngine.CanAttachHullHex(grid, catalog, new HexCoord(-3, 4), out _));
        // (-2, -1) touches only exterior Terraforming Core (-1, -1)/(-1, 0) -> must be blocked
        Assert.False(ShipGridEngine.CanAttachHullHex(grid, catalog, new HexCoord(-2, -1), out _));

        // (0, 2) touches non-exterior Power Core (0, 1) -> valid, adds HP/mass and narrows ENG (1, 1) arc from 7 to 5 headings
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(0, 2), out _));
        Assert.True(grid.Stats.MaxHp > initialHp);
        Assert.True(grid.Stats.ComputedSpeedSlotsPerSec < initialSpeed);
        var narrowedMask = grid.Stats.EngineOpenHeadingsMap["core_eng_6"];
        Assert.Equal(5, narrowedMask.Count(b => b));
        Assert.True(narrowedMask[11] && narrowedMask[0] && narrowedMask[1] && narrowedMask[2] && narrowedMask[3]);
    }

    [Fact]
    public void MultiCellModulesAggregateScanSpeedAndProbeSlots()
    {
        var (grid, catalog) = CreateStarter();

        // Uninstall Mk.I Survey Core -> Survey capability disabled
        var srvInst = grid.InstalledCores.Single(c => c.CoreId == "survey_core_mk1");
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, srvInst.InstanceId, out _));
        Assert.False(grid.Stats.HasPoweredSurveyCore);

        // Attach (0, 2) and (1, 2) so 3-hex I-shape Survey Array mounts horizontally across (-1,2),(0,2),(1,2)
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(0, 2), out _));
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(1, 2), out _));
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "survey_core_mk2_array", new HexCoord(0, 2), 0, out _));
        Assert.True(grid.Stats.HasPoweredSurveyCore);
        Assert.Equal(2.8f, grid.Stats.SurveyScanSpeedMult, 2);

        // Attach (2, 0) touching Power Core (1, 0) -> install 2nd Mining Core -> 2 slots
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(2, 0), out _));
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "mining_core_mk1", new HexCoord(2, 0), 0, out _));
        Assert.Equal(2, grid.Stats.PoweredMiningProbeSlots);

        // Attach (-1, 3) touching powered non-exterior (-1, 2) -> install 2nd Extraction Core -> 2 slots
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(-1, 3), out _));
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "extraction_core_mk1", new HexCoord(-1, 3), 0, out _));
        Assert.Equal(2, grid.Stats.PoweredExtractionProbeSlots);
    }

    [Fact]
    public void AllHullPresetsFrom6To15AreConnectedSymmetricDistinctAndHaveOpenStern()
    {
        var catalog = LoadCatalog();
        var expectedCounts = new Dictionary<int, int>
        {
            [6] = 2, [7] = 2, [8] = 3, [9] = 4, [10] = 4,
            [11] = 3, [12] = 6, [13] = 4, [14] = 3, [15] = 5
        };

        foreach (var (n, expectedCount) in expectedCounts)
        {
            var presets = catalog.GetShipPresetsForSize(n);
            Assert.Equal(expectedCount, presets.Count);
            var signatures = new HashSet<string>();

            foreach (var preset in presets)
            {
                Assert.Equal(n, preset.HexCount);
                Assert.Equal(n, preset.Cells.Count);
                Assert.True(preset.ViewAngleDeg == 0 || preset.ViewAngleDeg == 30, $"Unexpected angle {preset.ViewAngleDeg} on {preset.Id}");

                var hexSet = preset.Cells.Select(c => new HexCoord(c[0], c[1])).ToHashSet();
                Assert.Equal(n, hexSet.Count);
                Assert.Contains(HexCoord.Zero, hexSet);

                // Verify mirror symmetry relative to the preset's upright orientation
                Assert.All(hexSet, h =>
                {
                    var mirrored = preset.ViewAngleDeg == 0
                        ? HexCoord.MirrorHorizontal(h)
                        : new HexCoord(h.R, h.Q);
                    Assert.Contains(mirrored, hexSet);
                });

                // Verify single connected graph from (0, 0)
                var visited = new HashSet<HexCoord> { HexCoord.Zero };
                var q = new Queue<HexCoord>();
                q.Enqueue(HexCoord.Zero);
                while (q.Count > 0)
                {
                    var cur = q.Dequeue();
                    foreach (var nb in cur.Neighbors())
                    {
                        if (hexSet.Contains(nb) && visited.Add(nb)) q.Enqueue(nb);
                    }
                }
                Assert.Equal(n, visited.Count);

                // Verify at least one non-(0,0) tile has its stern thrust heading exposed
                int sternHeading = ShipGridEngine.GetSternThrustHeading(preset.ViewAngleDeg);
                Assert.Contains(hexSet, h => h != HexCoord.Zero && HexCoord.IsThrustHeadingOpen(hexSet, h, sternHeading));

                string sig = $"{preset.ViewAngleDeg}:" + string.Join(";", hexSet.OrderBy(h => h.Q).ThenBy(h => h.R));
                Assert.True(signatures.Add(sig), $"Duplicate preset at n={n}, id={preset.Id}");
            }
        }
    }

    [Fact]
    public void AutoConfigureCyclesPresetsForCurrentFieldSizeConservesHexesAndPowersEveryPreset()
    {
        // 1. Cycle through all 5 layouts on starter 15-hex field and wrap cleanly back to ship_15_3
        var (cycleGrid, catalog) = CreateStarter();
        var cycledIds = new List<string?>();
        var cycledAngles = new List<int>();
        for (int i = 0; i < 5; i++)
        {
            Assert.True(ShipGridEngine.TryCycleHullPreset(cycleGrid, catalog, null, out _));
            cycledIds.Add(cycleGrid.ActivePresetId);
            cycledAngles.Add(cycleGrid.PreferredViewAngleDeg);
            Assert.Equal(15, cycleGrid.HullHexes.Count);
            Assert.Equal(45, cycleGrid.HullHexes.Count + cycleGrid.Inventory.GetItemCount("hull_hex"));
        }
        Assert.Equal(new[] { "ship_15_4", "ship_15_5", "ship_15_1", "ship_15_2", "ship_15_3" }, cycledIds);
        Assert.Equal(new[] { 0, 0, 0, 30, 30 }, cycledAngles);

        // 2. Test EVERY preset across sizes 6..15 on matching field hex counts
        for (int targetSize = 6; targetSize <= 15; targetSize++)
        {
            var (grid, _) = CreateStarter();
            int initialTotal = grid.HullHexes.Count + grid.Inventory.GetItemCount("hull_hex");
            Assert.Equal(45, initialTotal);

            while (grid.HullHexes.Count > targetSize)
            {
                var removable = grid.HullHexes
                    .OrderByDescending(h => HexCoord.Distance(HexCoord.Zero, h))
                    .Cast<HexCoord?>()
                    .FirstOrDefault(h => ShipGridEngine.CanRemoveHullHex(grid, catalog, h!.Value, out _));
                if (!removable.HasValue)
                {
                    var stow =
                        grid.InstalledCores.FirstOrDefault(c => c.CoreId == "terraforming_core_mk1") ??
                        grid.InstalledCores.FirstOrDefault(c => c.CoreId is "synthesis_core_mk1" or "extraction_core_mk1" or "mining_core_mk1" or "survey_core_mk1") ??
                        grid.InstalledCores.Where(c => c.CoreId == "engine_core_mk1").Skip(1).FirstOrDefault() ??
                        grid.InstalledCores.Where(c => c.CoreId == "power_core_mk1").Skip(1).FirstOrDefault() ??
                        grid.InstalledCores.First(c => c.CoreId != "command_core_mk1");
                    Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, stow.InstanceId, out _));
                    continue;
                }
                Assert.True(ShipGridEngine.TryRemoveHullHex(grid, catalog, removable.Value, out _));
            }
            while (grid.HullHexes.Count < targetSize)
            {
                var attachable = ShipGridEngine.GetAttachableGhostHexes(grid, catalog)
                    .First(h => ShipGridEngine.CanAttachHullHex(grid, catalog, h, out _));
                Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, attachable, out _));
            }

            var presets = catalog.GetShipPresetsForSize(targetSize);
            int startIdx = presets.ToList().FindIndex(p => string.Equals(p.Id, grid.ActivePresetId, StringComparison.OrdinalIgnoreCase));
            for (int offset = 1; offset <= presets.Count; offset++)
            {
                var preset = presets[(startIdx + offset) % presets.Count];
                Assert.True(ShipGridEngine.TryCycleHullPreset(grid, catalog, null, out _));
                Assert.Equal(preset.Id, grid.ActivePresetId);
                Assert.Equal(targetSize, grid.HullHexes.Count);
                Assert.Equal(initialTotal, grid.HullHexes.Count + grid.Inventory.GetItemCount("hull_hex"));
                Assert.Equal(preset.ViewAngleDeg, grid.PreferredViewAngleDeg);

                int expectedHeading = ShipGridEngine.GetSternThrustHeading(preset.ViewAngleDeg);
                int openSternCount = grid.HullHexes.Count(h =>
                    h != HexCoord.Zero &&
                    HexCoord.IsThrustHeadingOpen(grid.HullHexes, h, expectedHeading));
                int installedEngineCount = grid.InstalledCores.Count(c => c.CoreId == "engine_core_mk1");
                string coresDump = string.Join(", ", grid.InstalledCores.Select(c => $"{c.CoreId}@{c.Origin}(pwr={grid.Stats.CorePoweredMap.GetValueOrDefault(c.InstanceId)})"));
                Assert.True(grid.Stats.CanMove, $"Preset {preset.Id} failed to move. Cores: [{coresDump}]");
                if (installedEngineCount <= openSternCount)
                {
                    Assert.True(
                        grid.Stats.DominantThrustHeading == expectedHeading,
                        $"Preset {preset.Id} failed: heading={grid.Stats.DominantThrustHeading} expected {expectedHeading}. Cores: [{coresDump}]");
                }
                else
                {
                    Assert.True(
                        grid.Stats.DominantThrustPower >= openSternCount * 12,
                        $"Preset {preset.Id} failed: thrust={grid.Stats.DominantThrustPower} expected >= {openSternCount * 12}. Cores: [{coresDump}]");
                }
            }
        }

        // 3. Field size outside 6..15 keeps hull untouched + JSON export check
        var (bigGrid, bigCatalog) = CreateStarter();
        while (bigGrid.HullHexes.Count < 16)
        {
            var next = ShipGridEngine.GetAttachableGhostHexes(bigGrid, bigCatalog)
                .First(h => ShipGridEngine.CanAttachHullHex(bigGrid, bigCatalog, h, out _));
            Assert.True(ShipGridEngine.TryAttachHullHex(bigGrid, bigCatalog, next, out _));
        }
        var beforeSet = bigGrid.HullHexes.ToHashSet();
        Assert.False(ShipGridEngine.TryCycleHullPreset(bigGrid, bigCatalog, null, out _));
        Assert.Equal(beforeSet, bigGrid.HullHexes);

        string exported = ShipGridEngine.ExportHullPresetJson(bigGrid, viewAngleDeg: 30);
        Assert.Contains("\"hexCount\": 16", exported);
        Assert.Contains("\"viewAngleDeg\": 30", exported);
    }

    [Fact]
    public void RotatedHexPixelRoundTripIsExactAtAll30DegreeAngles()
    {
        var origin = new Vector2(640f, 450f);
        const float hexSize = 32f;

        for (int deg = 0; deg < 360; deg += 30)
        {
            float rad = deg * (MathF.PI / 180f);
            for (int q = -4; q <= 4; q++)
            {
                for (int r = -4; r <= 4; r++)
                {
                    var h = new HexCoord(q, r);
                    if (HexCoord.Distance(HexCoord.Zero, h) > 4) continue;
                    var px = h.ToPixel(origin, hexSize, rad);
                    var roundTrip = HexCoord.FromPixel(origin, hexSize, px, rad);
                    Assert.Equal(h, roundTrip);
                }
            }
        }
    }

    [Fact]
    public void EngineThrustArcsIncludeOpenCornersAndExcludeBlockedCorners()
    {
        var center = HexCoord.Zero;

        // 1 open South face (dir 1) -> single span 68..112 deg, only heading 3 open
        var hullOneOpen = new HashSet<HexCoord>
        {
            center,
            center.Neighbor(0), center.Neighbor(2), center.Neighbor(3), center.Neighbor(4), center.Neighbor(5)
        };
        var spansOne = ShipGridEngine.ComputeCellThrustArcs(hullOneOpen, center);
        Assert.Single(spansOne);
        Assert.Equal(68f, spansOne[0].StartDeg, 1);
        Assert.Equal(112f, spansOne[0].EndDeg, 1);
        Assert.False(HexCoord.IsThrustHeadingOpen(hullOneOpen, center, 2)); // Blocked corner
        Assert.True(HexCoord.IsThrustHeadingOpen(hullOneOpen, center, 3));  // South edge open

        // 2 adjacent open faces (dir 0 SE & dir 1 S) -> 1 merged arc (8..112 deg) covering SE, SSE corner, and S
        var hullTwoAdj = new HashSet<HexCoord>(hullOneOpen);
        hullTwoAdj.Remove(center.Neighbor(0));
        var spansTwoAdj = ShipGridEngine.ComputeCellThrustArcs(hullTwoAdj, center);
        Assert.Single(spansTwoAdj);
        Assert.Equal(8f, spansTwoAdj[0].StartDeg, 1);
        Assert.Equal(112f, spansTwoAdj[0].EndDeg, 1);
        Assert.True(HexCoord.IsThrustHeadingOpen(hullTwoAdj, center, 1));
        Assert.True(HexCoord.IsThrustHeadingOpen(hullTwoAdj, center, 2)); // Open corner between SE & S!
        Assert.True(HexCoord.IsThrustHeadingOpen(hullTwoAdj, center, 3));
        Assert.False(HexCoord.IsThrustHeadingOpen(hullTwoAdj, center, 0));

        // 2 opposite open faces (dir 1 S & dir 4 N) -> 2 separate thrust arcs
        var hullTwoOpp = new HashSet<HexCoord>(hullOneOpen);
        hullTwoOpp.Remove(center.Neighbor(4));
        var spansTwoOpp = ShipGridEngine.ComputeCellThrustArcs(hullTwoOpp, center);
        Assert.Equal(2, spansTwoOpp.Count);

        // 6 open faces -> full 360-degree ring
        var hullSolo = new HashSet<HexCoord> { center };
        var spansSolo = ShipGridEngine.ComputeCellThrustArcs(hullSolo, center);
        Assert.Single(spansSolo);
        Assert.True(spansSolo[0].IsFullCircle);
        Assert.All(Enumerable.Range(0, 12), h => Assert.True(HexCoord.IsThrustHeadingOpen(hullSolo, center, h)));
    }

    [Fact]
    public void MoveHullHexSlidesEmptyOrOccupiedPodAtomicallyAndEnforcesConnectivity()
    {
        var (grid, catalog) = CreateStarter();
        int startSpare = grid.Inventory.GetItemCount("hull_hex");

        // 1. Uninstall Synthesis Core at (2, -1), then move the empty hull hex to valid perimeter slot (2, 0)
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_syn_9", out _));
        int startLockerCount = grid.Inventory.UninstalledCores.Count;
        Assert.True(ShipGridEngine.TryMoveHullHex(grid, catalog, new HexCoord(2, -1), new HexCoord(2, 0), out _));
        Assert.DoesNotContain(new HexCoord(2, -1), grid.HullHexes);
        Assert.Contains(new HexCoord(2, 0), grid.HullHexes);
        Assert.Equal(15, grid.HullHexes.Count);
        Assert.Equal(startSpare, grid.Inventory.GetItemCount("hull_hex"));

        // 2. Move a 1-hex removable core pod (Engine at (1, 1)) atomically with its underlying hull hex
        var engine = grid.InstalledCores.Single(c => c.InstanceId == "core_eng_6");
        Assert.Equal(new HexCoord(1, 1), engine.Origin);

        Assert.True(ShipGridEngine.TryMoveHullHex(grid, catalog, new HexCoord(1, 1), new HexCoord(-1, 3), out _));
        Assert.DoesNotContain(new HexCoord(1, 1), grid.HullHexes);
        Assert.Contains(new HexCoord(-1, 3), grid.HullHexes);
        Assert.Equal(new HexCoord(-1, 3), engine.Origin);
        Assert.Equal(15, grid.HullHexes.Count);
        Assert.Equal(startSpare, grid.Inventory.GetItemCount("hull_hex"));
        Assert.Equal(startLockerCount, grid.Inventory.UninstalledCores.Count);
        Assert.True(grid.Stats.CanMove);

        // 3. Enforce Command Core pod mobility alongside connectivity, exterior edge, and multi-hex guards
        var (guardGrid, guardCatalog) = CreateStarter();
        Assert.True(ShipGridEngine.CanMoveHullHex(guardGrid, guardCatalog, HexCoord.Zero, new HexCoord(0, 2), out _, out var cmdPod));
        Assert.NotNull(cmdPod);
        Assert.Equal("command_core_mk1", cmdPod!.CoreId);
        // Exterior-only attach target (-3, 4) touching only Engine (-2, 3) is blocked
        Assert.False(ShipGridEngine.CanMoveHullHex(guardGrid, guardCatalog, HexCoord.Zero, new HexCoord(-3, 4), out _, out _));

        // Multi-hex Terraforming Core occupying (-1, -1) prevents moving one tile of the hull underneath it
        Assert.False(ShipGridEngine.CanMoveHullHex(guardGrid, guardCatalog, new HexCoord(-1, -1), new HexCoord(0, 2), out _, out _));
    }

    [Fact]
    public void MoveCoreSupportsSelfOverlapMultiHexShiftAndOneHexSwap()
    {
        var (grid, catalog) = CreateStarter();
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_ext_11", out _));
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_syn_9", out _));
        Assert.True(ShipGridEngine.TryUninstallCore(grid, catalog, "core_eng_7", out _));
        Assert.True(ShipGridEngine.TryAttachHullHex(grid, catalog, new HexCoord(2, 0), out _));
        Assert.True(ShipGridEngine.TryInstallCore(grid, catalog, "engine_core_mk2_heavy", new HexCoord(2, -2), 0, out _));

        var heavyEngine = grid.InstalledCores.Single(c => c.CoreId == "engine_core_mk2_heavy");
        int lockerAfterInstall = grid.Inventory.UninstalledCores.Count;

        // 1. Self-overlapping multi-hex shift from [(2,-2),(2,-1)] to [(2,-1),(2,0)]
        Assert.True(ShipGridEngine.TryMoveCore(grid, catalog, heavyEngine.InstanceId, new HexCoord(2, -1), 0, out _));
        Assert.Equal(new HexCoord(2, -1), heavyEngine.Origin);
        Assert.Equal(lockerAfterInstall, grid.Inventory.UninstalledCores.Count);

        // 2. Self-overlapping rotation shift in place from [(2,-1),(2,0)] to [(2,-1),(3,-2)]
        Assert.True(ShipGridEngine.TryMoveCore(grid, catalog, heavyEngine.InstanceId, new HexCoord(2, -1), 4, out _));
        Assert.Equal(new HexCoord(2, -1), heavyEngine.Origin);
        Assert.Equal(4, heavyEngine.RotationStep);
        var heavyCells = ShipGridEngine.GetFootprintCells(catalog.Cores[heavyEngine.CoreId], heavyEngine.Origin, heavyEngine.RotationStep);
        Assert.Contains(new HexCoord(2, -1), heavyCells);
        Assert.Contains(new HexCoord(3, -2), heavyCells);

        // 3. Atomic 1-hex swap between Power Core (0, 1) and Engine Core (1, 1) without touching inventory
        var powerCore = grid.InstalledCores.Single(c => c.InstanceId == "core_pwr_2");
        var starterEngine = grid.InstalledCores.Single(c => c.InstanceId == "core_eng_6");
        Assert.True(ShipGridEngine.TryMoveCore(grid, catalog, powerCore.InstanceId, new HexCoord(1, 1), 0, out _));
        Assert.Equal(new HexCoord(1, 1), powerCore.Origin);
        Assert.Equal(new HexCoord(0, 1), starterEngine.Origin);
        Assert.Equal(lockerAfterInstall, grid.Inventory.UninstalledCores.Count);

        // 4. Reject 1-hex swap if exterior partner (Engine at (0, 1)) would land on completely interior Command Core tile (0, 0)
        var (swapGuardGrid, swapGuardCatalog) = CreateStarter();
        var cmdCore = swapGuardGrid.InstalledCores.Single(c => c.InstanceId == "core_cmd_0");
        Assert.False(ShipGridEngine.CanMoveCore(
            swapGuardGrid,
            swapGuardCatalog,
            cmdCore.InstanceId,
            new HexCoord(1, 1),
            newRotationStep: 0,
            out _,
            out _,
            out _));
    }
}
