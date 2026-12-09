using System.Numerics;
using System.Text.Json;

namespace PolyhexGridSolver;

public readonly record struct ThrustArcSpan(float StartDeg, float EndDeg, bool IsFullCircle);

/// <summary>
/// Headless solver and validator for modular axial hex hulls, polyhex core footprints,
/// adjacent power clusters, dominant engine thrust, and capability aggregation.
/// </summary>
public static class ShipGridEngine
{
    public static HullGridState CreateStarterGrid(GridCatalog catalog)
    {
        var preset = catalog.ShipPresets.FirstOrDefault(p =>
            string.Equals(p.Id, "ship_15_3", StringComparison.OrdinalIgnoreCase));

        var grid = new HullGridState
        {
            Name = "ModularHull-01",
            PreferredViewAngleDeg = preset?.ViewAngleDeg ?? 30,
            ActivePresetId = preset?.Id ?? "ship_15_3",
            NextCoreInstanceSeq = 20
        };

        // 15-hex Pointy-Top starter layout (ship_15_3, 30 deg) centered around Command Core at (0, 0)
        if (preset != null && preset.Cells.Count > 0)
        {
            foreach (int[] cell in preset.Cells)
            {
                if (cell.Length >= 2)
                {
                    grid.HullHexes.Add(new HexCoord(cell[0], cell[1]));
                }
            }
        }
        else
        {
            HexCoord[] fallbackHull =
            {
                new(-1, -1), new(-1, 0), new(0, -1),
                new(-2, 2), new(-1, 1), new(0, 0), new(1, -1), new(2, -2),
                new(-2, 3), new(-1, 2), new(0, 1), new(1, 0), new(2, -1), new(3, -2),
                new(1, 1)
            };
            foreach (var h in fallbackHull)
            {
                grid.HullHexes.Add(h);
            }
        }

        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_cmd_0",
            CoreId = "command_core_mk1",
            Origin = new HexCoord(0, 0),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_pwr_1",
            CoreId = "power_core_mk1",
            Origin = new HexCoord(-1, 1),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_pwr_2",
            CoreId = "power_core_mk1",
            Origin = new HexCoord(0, 1),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_pwr_3",
            CoreId = "power_core_mk1",
            Origin = new HexCoord(1, 0),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_pwr_4",
            CoreId = "power_core_mk1",
            Origin = new HexCoord(1, -1),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_eng_5",
            CoreId = "engine_core_mk1",
            Origin = new HexCoord(-2, 3),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_eng_6",
            CoreId = "engine_core_mk1",
            Origin = new HexCoord(1, 1),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_eng_7",
            CoreId = "engine_core_mk1",
            Origin = new HexCoord(3, -2),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_srv_8",
            CoreId = "survey_core_mk1",
            Origin = new HexCoord(-1, 2),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_syn_9",
            CoreId = "synthesis_core_mk1",
            Origin = new HexCoord(2, -1),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_min_10",
            CoreId = "mining_core_mk1",
            Origin = new HexCoord(-2, 2),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_ext_11",
            CoreId = "extraction_core_mk1",
            Origin = new HexCoord(2, -2),
            RotationStep = 0
        });
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = "core_trm_12",
            CoreId = "terraforming_core_mk1",
            Origin = new HexCoord(-1, -1),
            RotationStep = 0
        });

        // 15 installed + 30 spare = 45 total hull hexes
        grid.Inventory.Items["hull_hex"] = 30;

        grid.Inventory.UninstalledCores.Add("power_core_mk1");
        grid.Inventory.UninstalledCores.Add("power_core_mk2_tri");
        grid.Inventory.UninstalledCores.Add("engine_core_mk1");
        grid.Inventory.UninstalledCores.Add("engine_core_mk2_heavy");
        grid.Inventory.UninstalledCores.Add("survey_core_mk2_array");
        grid.Inventory.UninstalledCores.Add("mining_core_mk1");
        grid.Inventory.UninstalledCores.Add("extraction_core_mk1");
        grid.Inventory.UninstalledCores.Add("synthesis_core_mk1");
        grid.Inventory.UninstalledCores.Add("terraforming_core_mk1");

        RecalculateStats(grid, catalog);
        return grid;
    }

    public static List<HexCoord> GetFootprintCells(CoreDef def, HexCoord origin, int rotationStep)
    {
        var cells = new List<HexCoord>(def.Cells.Count);
        foreach (int[] offset in def.Cells)
        {
            var local = new HexCoord(offset[0], offset[1]).RotateCW(rotationStep);
            cells.Add(new HexCoord(origin.Q + local.Q, origin.R + local.R));
        }
        return cells;
    }

    public static bool IsExteriorHex(HashSet<HexCoord> hull, HexCoord h)
    {
        if (!hull.Contains(h)) return false;
        foreach (var n in h.Neighbors())
        {
            if (!hull.Contains(n)) return true;
        }
        return false;
    }

    public static Dictionary<HexCoord, InstalledCoreInstance> BuildOccupancyMap(HullGridState grid, GridCatalog catalog)
    {
        var map = new Dictionary<HexCoord, InstalledCoreInstance>();
        foreach (var inst in grid.InstalledCores)
        {
            if (!catalog.Cores.TryGetValue(inst.CoreId, out var def)) continue;
            foreach (var cell in GetFootprintCells(def, inst.Origin, inst.RotationStep))
            {
                map[cell] = inst;
            }
        }
        return map;
    }

    public static IEnumerable<HexCoord> GetAttachableGhostHexes(HullGridState grid, GridCatalog catalog)
    {
        var candidates = new HashSet<HexCoord>();
        foreach (var h in grid.HullHexes)
        {
            foreach (var n in h.Neighbors())
            {
                if (!grid.HullHexes.Contains(n))
                {
                    candidates.Add(n);
                }
            }
        }
        return candidates;
    }

    public static bool CanAttachHullHex(HullGridState grid, GridCatalog catalog, HexCoord target, out string reason)
    {
        if (grid.HullHexes.Contains(target))
        {
            reason = "Hex is already part of the hull.";
            return false;
        }

        var occupancy = BuildOccupancyMap(grid, catalog);
        var simulatedHull = new HashSet<HexCoord>(grid.HullHexes) { target };
        return ValidateAttachAndExteriorSafety(
            grid.HullHexes,
            simulatedHull,
            occupancy,
            grid.InstalledCores,
            catalog,
            target,
            out reason);
    }

    public static bool TryAttachHullHex(HullGridState grid, GridCatalog catalog, HexCoord target, out string summary)
    {
        if (grid.Inventory.GetItemCount("hull_hex") <= 0)
        {
            summary = "No spare Hull Hexes in inventory.";
            return false;
        }

        if (!CanAttachHullHex(grid, catalog, target, out string reason))
        {
            summary = $"Cannot attach Hull Hex at {target}: {reason}";
            return false;
        }

        grid.Inventory.TryConsumeItem("hull_hex", 1);
        grid.HullHexes.Add(target);
        grid.ActivePresetId = null;
        RecalculateStats(grid, catalog);
        summary = $"Attached Hull Hex at {target}. HP: {grid.Stats.MaxHp}, Speed: {grid.Stats.ComputedSpeedSlotsPerSec:0.00}.";
        return true;
    }

    public static bool CanRemoveHullHex(HullGridState grid, GridCatalog catalog, HexCoord target, out string reason)
    {
        if (!grid.HullHexes.Contains(target))
        {
            reason = "Hex is not part of the hull.";
            return false;
        }
        if (grid.HullHexes.Count <= 1)
        {
            reason = "Cannot remove the last remaining hull hex.";
            return false;
        }

        var occ = BuildOccupancyMap(grid, catalog);
        if (occ.TryGetValue(target, out var core))
        {
            catalog.Cores.TryGetValue(core.CoreId, out var def);
            string cName = def != null ? def.Name : core.CoreId;
            reason = def != null && !def.Removable
                ? $"Move {cName} before removing this hull tile."
                : $"Uninstall {cName} before removing this hull tile.";
            return false;
        }

        var remaining = new HashSet<HexCoord>(grid.HullHexes);
        remaining.Remove(target);
        if (!IsHullConnected(remaining))
        {
            reason = "Removing this hex would split the hull into disconnected pieces.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static bool TryRemoveHullHex(HullGridState grid, GridCatalog catalog, HexCoord target, out string summary)
    {
        if (!CanRemoveHullHex(grid, catalog, target, out string reason))
        {
            summary = $"Cannot remove Hull Hex at {target}: {reason}";
            return false;
        }

        grid.HullHexes.Remove(target);
        grid.Inventory.AddItem("hull_hex", 1);
        grid.ActivePresetId = null;
        RecalculateStats(grid, catalog);
        summary = $"Removed Hull Hex at {target} (+1 Hull Hex to inventory).";
        return true;
    }

    /// <summary>
    /// Validates whether moving a hull hex (empty or carrying any 1-hex core pod, including Command Core)
    /// from <paramref name="from"/> to <paramref name="to"/> preserves connectivity and exterior-core rules.
    /// </summary>
    public static bool CanMoveHullHex(
        HullGridState grid,
        GridCatalog catalog,
        HexCoord from,
        HexCoord to,
        out string reason,
        out InstalledCoreInstance? carriedCore)
    {
        carriedCore = null;
        if (from == to)
        {
            reason = "Select a different destination hex.";
            return false;
        }
        if (!grid.HullHexes.Contains(from))
        {
            reason = "Source hex is not part of the hull.";
            return false;
        }
        if (grid.HullHexes.Contains(to))
        {
            reason = "Destination hex is already part of the hull.";
            return false;
        }

        var occupancy = BuildOccupancyMap(grid, catalog);
        CoreDef? carriedDef = null;
        if (occupancy.TryGetValue(from, out var occ))
        {
            catalog.Cores.TryGetValue(occ.CoreId, out carriedDef);
            if (carriedDef != null && carriedDef.Cells.Count > 1)
            {
                reason = $"Multi-hex {carriedDef.Name} spans multiple tiles; move or uninstall the core first.";
                return false;
            }
            carriedCore = occ;
        }

        var remainingHull = new HashSet<HexCoord>(grid.HullHexes);
        remainingHull.Remove(from);
        var simulatedHull = new HashSet<HexCoord>(remainingHull) { to };

        string? carriedId = carriedCore?.InstanceId;
        var otherCores = grid.InstalledCores
            .Where(c => carriedId == null || !string.Equals(c.InstanceId, carriedId, StringComparison.OrdinalIgnoreCase));

        if (!ValidateAttachAndExteriorSafety(remainingHull, simulatedHull, occupancy, otherCores, catalog, to, out reason))
        {
            return false;
        }

        if (!IsHullConnected(simulatedHull))
        {
            reason = "Moving this hex would disconnect part of the hull.";
            return false;
        }

        if (carriedCore != null && carriedDef != null && carriedDef.RequiresExterior && !IsExteriorHex(simulatedHull, to))
        {
            reason = $"Moved {carriedDef.Name} requires an exposed exterior hull edge at {to}.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    /// <summary>
    /// Returns all empty perimeter coordinates where the hull hex (and optional 1-hex pod) at
    /// <paramref name="from"/> can legally move.
    /// </summary>
    public static HashSet<HexCoord> GetMovableHullDestinations(HullGridState grid, GridCatalog catalog, HexCoord from)
    {
        var destinations = new HashSet<HexCoord>();
        if (!grid.HullHexes.Contains(from))
        {
            return destinations;
        }

        var candidates = new HashSet<HexCoord>();
        foreach (var h in grid.HullHexes)
        {
            if (h == from) continue;
            foreach (var n in h.Neighbors())
            {
                if (!grid.HullHexes.Contains(n))
                {
                    candidates.Add(n);
                }
            }
        }

        foreach (var candidate in candidates)
        {
            if (CanMoveHullHex(grid, catalog, from, candidate, out _, out _))
            {
                destinations.Add(candidate);
            }
        }

        return destinations;
    }

    /// <summary>
    /// Atomically moves an empty hull hex or a 1-hex core pod from <paramref name="from"/>
    /// to <paramref name="to"/> without removing or re-adding items in inventory.
    /// </summary>
    public static bool TryMoveHullHex(
        HullGridState grid,
        GridCatalog catalog,
        HexCoord from,
        HexCoord to,
        out string summary)
    {
        if (!CanMoveHullHex(grid, catalog, from, to, out string reason, out var carriedCore))
        {
            summary = $"Cannot move Hull Hex: {reason}";
            return false;
        }

        grid.HullHexes.Remove(from);
        grid.HullHexes.Add(to);
        if (carriedCore != null)
        {
            carriedCore.Origin = to;
            carriedCore.RotationStep = ((carriedCore.RotationStep % 6) + 6) % 6;
        }

        grid.ActivePresetId = null;
        RecalculateStats(grid, catalog);
        if (carriedCore != null && catalog.Cores.TryGetValue(carriedCore.CoreId, out var cDef))
        {
            summary = $"Moved {cDef.Name} + Hull Hex from {from} to {to}.";
        }
        else
        {
            summary = $"Moved Hull Hex from {from} to {to}.";
        }
        return true;
    }

    public static bool CanPlaceCore(
        HullGridState grid,
        GridCatalog catalog,
        string coreId,
        HexCoord origin,
        int rotationStep,
        out string reason,
        out List<HexCoord> cells)
    {
        cells = new List<HexCoord>();

        if (!catalog.Cores.TryGetValue(coreId, out var def))
        {
            reason = $"Unknown core '{coreId}'.";
            return false;
        }

        return ValidateCorePlacementCells(
            grid,
            catalog,
            def,
            origin,
            rotationStep,
            movingInstance: null,
            allowOneHexSwap: false,
            out reason,
            out cells,
            out _);
    }

    public static bool TryInstallCore(
        HullGridState grid,
        GridCatalog catalog,
        string coreId,
        HexCoord origin,
        int rotationStep,
        out string summary)
    {
        int lockerIdx = grid.Inventory.UninstalledCores.FindIndex(c => string.Equals(c, coreId, StringComparison.OrdinalIgnoreCase));
        if (lockerIdx < 0)
        {
            summary = $"Core '{coreId}' is not available in inventory.";
            return false;
        }

        if (!CanPlaceCore(grid, catalog, coreId, origin, rotationStep, out string reason, out _))
        {
            summary = $"Cannot install core: {reason}";
            return false;
        }

        grid.Inventory.UninstalledCores.RemoveAt(lockerIdx);
        var def = catalog.Cores[coreId];
        string instId = $"core_{++grid.NextCoreInstanceSeq}";
        grid.InstalledCores.Add(new InstalledCoreInstance
        {
            InstanceId = instId,
            CoreId = def.Id,
            Origin = origin,
            RotationStep = ((rotationStep % 6) + 6) % 6
        });

        RecalculateStats(grid, catalog);
        summary = $"Installed {def.Name} at {origin}. Power: {grid.Stats.TotalPowerDemand}/{grid.Stats.TotalPowerGenerated}.";
        return true;
    }

    public static bool TryUninstallCore(
        HullGridState grid,
        GridCatalog catalog,
        string instanceId,
        out string summary)
    {
        int idx = grid.InstalledCores.FindIndex(c => string.Equals(c.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase));
        if (idx < 0)
        {
            summary = "Installed core not found.";
            return false;
        }

        var inst = grid.InstalledCores[idx];
        if (!catalog.Cores.TryGetValue(inst.CoreId, out var def))
        {
            summary = $"Unknown core '{inst.CoreId}'.";
            return false;
        }

        if (!def.Removable)
        {
            summary = $"{def.Name} cannot be uninstalled.";
            return false;
        }

        grid.InstalledCores.RemoveAt(idx);
        grid.Inventory.UninstalledCores.Add(inst.CoreId);
        RecalculateStats(grid, catalog);
        summary = $"Uninstalled {def.Name} to inventory.";
        return true;
    }

    /// <summary>
    /// Validates moving or rotating an installed core (including unremovable Command Core) across
    /// existing hull tiles, supporting multi-hex self-overlap shifts and atomic 1-hex core swaps.
    /// </summary>
    public static bool CanMoveCore(
        HullGridState grid,
        GridCatalog catalog,
        string instanceId,
        HexCoord newOrigin,
        int newRotationStep,
        out string reason,
        out List<HexCoord> cells,
        out InstalledCoreInstance? swapPartner)
    {
        cells = new List<HexCoord>();
        swapPartner = null;

        var inst = grid.InstalledCores.FirstOrDefault(c =>
            string.Equals(c.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase));
        if (inst == null)
        {
            reason = "Installed core not found.";
            return false;
        }

        if (!catalog.Cores.TryGetValue(inst.CoreId, out var def))
        {
            reason = $"Unknown core '{inst.CoreId}'.";
            return false;
        }

        return ValidateCorePlacementCells(
            grid,
            catalog,
            def,
            newOrigin,
            newRotationStep,
            movingInstance: inst,
            allowOneHexSwap: true,
            out reason,
            out cells,
            out swapPartner);
    }

    /// <summary>
    /// Relocates or swaps an already-installed core without moving it through inventory.
    /// </summary>
    public static bool TryMoveCore(
        HullGridState grid,
        GridCatalog catalog,
        string instanceId,
        HexCoord newOrigin,
        int newRotationStep,
        out string summary)
    {
        if (!CanMoveCore(grid, catalog, instanceId, newOrigin, newRotationStep, out string reason, out _, out var swapPartner))
        {
            summary = $"Cannot move core: {reason}";
            return false;
        }

        var inst = grid.InstalledCores.First(c =>
            string.Equals(c.InstanceId, instanceId, StringComparison.OrdinalIgnoreCase));
        var def = catalog.Cores[inst.CoreId];
        var oldOrigin = inst.Origin;
        int oldRot = inst.RotationStep;
        int normRot = ((newRotationStep % 6) + 6) % 6;

        if (oldOrigin == newOrigin && oldRot == normRot && swapPartner == null)
        {
            summary = $"{def.Name} left in place at {newOrigin}.";
            return true;
        }

        inst.Origin = newOrigin;
        inst.RotationStep = normRot;
        if (swapPartner != null)
        {
            swapPartner.Origin = oldOrigin;
        }

        RecalculateStats(grid, catalog);
        if (swapPartner != null && catalog.Cores.TryGetValue(swapPartner.CoreId, out var swapDef))
        {
            summary = $"Swapped {def.Name} ({oldOrigin}) with {swapDef.Name} ({newOrigin}).";
        }
        else if (oldOrigin == newOrigin)
        {
            summary = $"Rotated {def.Name} at {newOrigin}.";
        }
        else
        {
            summary = $"Moved {def.Name} from {oldOrigin} to {newOrigin}.";
        }
        return true;
    }

    public static bool TryCycleHullPreset(
        HullGridState grid,
        GridCatalog catalog,
        int? presetIndex,
        out string summary)
    {
        int fieldHexes = grid.HullHexes.Count;
        var presets = catalog.GetShipPresetsForSize(fieldHexes);
        if (presets.Count == 0)
        {
            summary = $"No Auto-Configure presets for {fieldHexes} hexes yet (supported: 6-15 hexes).";
            return false;
        }

        int targetIndex;
        if (presetIndex.HasValue)
        {
            targetIndex = ((presetIndex.Value % presets.Count) + presets.Count) % presets.Count;
        }
        else
        {
            int curIdx = -1;
            if (!string.IsNullOrEmpty(grid.ActivePresetId))
            {
                for (int i = 0; i < presets.Count; i++)
                {
                    if (string.Equals(presets[i].Id, grid.ActivePresetId, StringComparison.OrdinalIgnoreCase))
                    {
                        curIdx = i;
                        break;
                    }
                }
            }
            targetIndex = curIdx >= 0 ? (curIdx + 1) % presets.Count : 0;
        }

        var chosen = presets[targetIndex];
        return ApplyHullPreset(grid, catalog, chosen, out summary);
    }

    private static bool IsHullConnected(HashSet<HexCoord> hull)
    {
        if (hull.Count == 0)
        {
            return false;
        }

        var start = hull.First();
        var visited = new HashSet<HexCoord> { start };
        var queue = new Queue<HexCoord>();
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            var cur = queue.Dequeue();
            foreach (var n in cur.Neighbors())
            {
                if (hull.Contains(n) && visited.Add(n))
                {
                    queue.Enqueue(n);
                }
            }
        }

        return visited.Count == hull.Count;
    }

    private static bool ValidateAttachAndExteriorSafety(
        HashSet<HexCoord> baseHull,
        HashSet<HexCoord> simulatedHull,
        Dictionary<HexCoord, InstalledCoreInstance> baseOccupancy,
        IEnumerable<InstalledCoreInstance> coresToVerify,
        GridCatalog catalog,
        HexCoord target,
        out string reason)
    {
        bool touchesAnyHull = false;
        bool touchesAttachableEdge = false;

        foreach (var n in target.Neighbors())
        {
            if (!baseHull.Contains(n)) continue;
            touchesAnyHull = true;

            if (baseOccupancy.TryGetValue(n, out var occ) &&
                catalog.Cores.TryGetValue(occ.CoreId, out var def) &&
                def.RequiresExterior)
            {
                continue;
            }
            touchesAttachableEdge = true;
        }

        if (!touchesAnyHull)
        {
            reason = "Hull Hex must touch an existing hull tile.";
            return false;
        }

        if (!touchesAttachableEdge)
        {
            reason = "Cannot attach to an edge hosting only an exterior core.";
            return false;
        }

        foreach (var inst in coresToVerify)
        {
            if (!catalog.Cores.TryGetValue(inst.CoreId, out var def) || !def.RequiresExterior) continue;
            var cells = GetFootprintCells(def, inst.Origin, inst.RotationStep);
            if (!cells.Any(c => IsExteriorHex(simulatedHull, c)))
            {
                reason = $"Placing a hull hex here would bury exterior {def.Name}.";
                return false;
            }
        }

        reason = string.Empty;
        return true;
    }

    private static bool ValidateCorePlacementCells(
        HullGridState grid,
        GridCatalog catalog,
        CoreDef def,
        HexCoord origin,
        int rotationStep,
        InstalledCoreInstance? movingInstance,
        bool allowOneHexSwap,
        out string reason,
        out List<HexCoord> cells,
        out InstalledCoreInstance? swapPartner)
    {
        swapPartner = null;
        cells = GetFootprintCells(def, origin, rotationStep);
        var occupancy = BuildOccupancyMap(grid, catalog);

        foreach (var cell in cells)
        {
            if (!grid.HullHexes.Contains(cell))
            {
                reason = $"Tile {cell} is outside the hull (attach more Hull Hexes first).";
                return false;
            }
            if (occupancy.TryGetValue(cell, out var existing))
            {
                if (movingInstance != null &&
                    string.Equals(existing.InstanceId, movingInstance.InstanceId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (allowOneHexSwap &&
                    movingInstance != null &&
                    def.Cells.Count == 1 &&
                    catalog.Cores.TryGetValue(existing.CoreId, out var existingDef) &&
                    existingDef.Cells.Count == 1)
                {
                    swapPartner = existing;
                    continue;
                }

                string existingName = catalog.Cores.TryGetValue(existing.CoreId, out var edef) ? edef.Name : existing.CoreId;
                reason = $"Tile {cell} is already occupied by {existingName}.";
                return false;
            }
        }

        if (def.RequiresExterior && !cells.Any(c => IsExteriorHex(grid.HullHexes, c)))
        {
            reason = $"{def.Name} requires at least one exposed exterior hull edge.";
            return false;
        }

        if (swapPartner != null &&
            movingInstance != null &&
            catalog.Cores.TryGetValue(swapPartner.CoreId, out var swapDef) &&
            swapDef.RequiresExterior &&
            !IsExteriorHex(grid.HullHexes, movingInstance.Origin))
        {
            reason = $"Swap blocked: {swapDef.Name} requires an exposed exterior hull edge at {movingInstance.Origin}.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public static bool[] ComputeCoreOpenHeadings(HashSet<HexCoord> hull, IReadOnlyList<HexCoord> cells)
    {
        var mask = new bool[12];
        foreach (var cell in cells)
        {
            for (int h = 0; h < 12; h++)
            {
                if (HexCoord.IsThrustHeadingOpen(hull, cell, h))
                {
                    mask[h] = true;
                }
            }
        }
        return mask;
    }

    public static List<ThrustArcSpan> ComputeCellThrustArcs(HashSet<HexCoord> hull, HexCoord cell)
    {
        var open = new bool[6];
        int openCount = 0;
        for (int d = 0; d < 6; d++)
        {
            open[d] = !hull.Contains(cell.Neighbor(d));
            if (open[d]) openCount++;
        }

        var spans = new List<ThrustArcSpan>();
        if (openCount == 0) return spans;
        if (openCount == 6)
        {
            spans.Add(new ThrustArcSpan(0f, 360f, true));
            return spans;
        }

        int blockedIdx = 0;
        for (int d = 0; d < 6; d++)
        {
            if (!open[d])
            {
                blockedIdx = d;
                break;
            }
        }

        int step = 0;
        while (step < 6)
        {
            int dir = (blockedIdx + 1 + step) % 6;
            if (!open[dir])
            {
                step++;
                continue;
            }

            int runStart = dir;
            int runLen = 0;
            while (step < 6 && open[(blockedIdx + 1 + step) % 6])
            {
                runLen++;
                step++;
            }

            // Inset slightly from blocked flanking hull edges while sweeping freely across open corners
            float startDeg = runStart * 60f + 8f;
            float endDeg = (runStart + runLen) * 60f - 8f;
            spans.Add(new ThrustArcSpan(startDeg, endDeg, false));
        }

        return spans;
    }

    public static string FormatOpenThrustSummary(bool[] mask)
    {
        int count = mask.Count(b => b);
        if (count == 0) return "Blocked";
        if (count == 12) return "All 360 deg";

        int blockedIdx = 0;
        for (int h = 0; h < 12; h++)
        {
            if (!mask[h])
            {
                blockedIdx = h;
                break;
            }
        }

        var parts = new List<string>();
        int step = 0;
        while (step < 12)
        {
            int h = (blockedIdx + 1 + step) % 12;
            if (!mask[h])
            {
                step++;
                continue;
            }

            int runStart = h;
            int runLast = h;
            while (step < 12 && mask[(blockedIdx + 1 + step) % 12])
            {
                runLast = (blockedIdx + 1 + step) % 12;
                step++;
            }

            parts.Add(runStart == runLast
                ? HexCoord.ThrustHeadingNames[runStart]
                : $"{HexCoord.ThrustHeadingShort[runStart]}..{HexCoord.ThrustHeadingShort[runLast]}");
        }

        return parts.Count == 1
            ? $"{parts[0]} ({count})"
            : $"{string.Join(", ", parts)} ({count})";
    }

    public static void RecalculateStats(HullGridState grid, GridCatalog catalog)
    {
        int hullCount = grid.HullHexes.Count;
        int maxHp = hullCount * 20;
        float totalMass = 12f + hullCount * 4.0f;

        var cellMap = new Dictionary<string, List<HexCoord>>(StringComparer.OrdinalIgnoreCase);
        var powerInstances = new List<(InstalledCoreInstance Inst, CoreDef Def, List<HexCoord> Cells)>();
        var workInstances = new List<(InstalledCoreInstance Inst, CoreDef Def, List<HexCoord> Cells)>();

        foreach (var inst in grid.InstalledCores)
        {
            if (!catalog.Cores.TryGetValue(inst.CoreId, out var def)) continue;
            var cells = GetFootprintCells(def, inst.Origin, inst.RotationStep);
            cellMap[inst.InstanceId] = cells;

            if (def.Capabilities.Contains("power", StringComparer.OrdinalIgnoreCase))
            {
                powerInstances.Add((inst, def, cells));
            }
            else
            {
                workInstances.Add((inst, def, cells));
            }
        }

        // Group Power Cores into connected adjacent clusters (distance <= 1)
        var powerClusters = new List<PowerClusterInfo>();
        var powerClusterLinks = new List<(HexCoord A, HexCoord B)>();
        var visitedPower = new HashSet<int>();
        var clusterRemaining = new List<int>();
        var poweredHexes = new HashSet<HexCoord>();

        for (int i = 0; i < powerInstances.Count; i++)
        {
            if (!visitedPower.Add(i)) continue;

            var compIndices = new List<int>();
            var queue = new Queue<int>();
            queue.Enqueue(i);

            while (queue.Count > 0)
            {
                int cur = queue.Dequeue();
                compIndices.Add(cur);

                for (int j = 0; j < powerInstances.Count; j++)
                {
                    if (cur == j) continue;
                    bool adjacent = AreCoreCellsAdjacent(powerInstances[cur].Cells, powerInstances[j].Cells, out var pairA, out var pairB);
                    if (adjacent)
                    {
                        if (cur < j)
                        {
                            powerClusterLinks.Add((pairA, pairB));
                        }
                        if (visitedPower.Add(j))
                        {
                            queue.Enqueue(j);
                        }
                    }
                }
            }

            int clusterCoreCount = compIndices.Count;
            float bonusMult = 1.0f + MathF.Min(0.60f, 0.15f * (clusterCoreCount - 1));
            int sumBase = compIndices.Sum(idx => powerInstances[idx].Def.PowerOutput);
            int effectiveOut = (int)MathF.Round(sumBase * bonusMult);
            int maxBaseRange = compIndices.Max(idx => powerInstances[idx].Def.PowerRange);
            int rangeBonus = clusterCoreCount >= 3 ? 2 : (clusterCoreCount == 2 ? 1 : 0);
            int effectiveRange = maxBaseRange + rangeBonus;

            var srcHexes = compIndices.SelectMany(idx => powerInstances[idx].Cells).Distinct().ToList();
            var ids = compIndices.Select(idx => powerInstances[idx].Inst.InstanceId).ToList();

            foreach (var h in grid.HullHexes)
            {
                if (srcHexes.Any(s => HexCoord.Distance(h, s) <= effectiveRange))
                {
                    poweredHexes.Add(h);
                }
            }

            powerClusters.Add(new PowerClusterInfo(
                powerClusters.Count + 1,
                ids,
                srcHexes,
                sumBase,
                bonusMult,
                effectiveOut,
                effectiveRange,
                UsedPower: 0,
                IsOverloaded: false));
            clusterRemaining.Add(effectiveOut);
        }

        // Priority sort work cores so engines and survey retain power first during brownouts
        static int PriorityOf(CoreDef def)
        {
            if (def.SelfPowered) return 0;
            if (def.Capabilities.Contains("engine", StringComparer.OrdinalIgnoreCase)) return 1;
            if (def.Capabilities.Contains("survey", StringComparer.OrdinalIgnoreCase)) return 2;
            if (def.Capabilities.Contains("mining", StringComparer.OrdinalIgnoreCase)) return 3;
            return 4;
        }

        var corePoweredMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in powerInstances)
        {
            corePoweredMap[p.Inst.InstanceId] = true;
        }

        int totalDemand = 0;
        var sortedWork = workInstances.OrderBy(w => PriorityOf(w.Def)).ThenBy(w => w.Inst.InstanceId).ToList();
        foreach (var (inst, def, cells) in sortedWork)
        {
            if (def.SelfPowered || def.PowerDraw <= 0)
            {
                corePoweredMap[inst.InstanceId] = true;
                continue;
            }

            totalDemand += def.PowerDraw;

            int bestClusterIdx = -1;
            int bestRemaining = -1;
            for (int cIdx = 0; cIdx < powerClusters.Count; cIdx++)
            {
                var cl = powerClusters[cIdx];
                bool inRange = cells.Any(c => cl.SourceHexes.Any(s => HexCoord.Distance(c, s) <= cl.EffectiveRange));
                if (!inRange) continue;

                if (clusterRemaining[cIdx] >= def.PowerDraw && clusterRemaining[cIdx] > bestRemaining)
                {
                    bestRemaining = clusterRemaining[cIdx];
                    bestClusterIdx = cIdx;
                }
            }

            if (bestClusterIdx >= 0)
            {
                clusterRemaining[bestClusterIdx] -= def.PowerDraw;
                corePoweredMap[inst.InstanceId] = true;
            }
            else
            {
                corePoweredMap[inst.InstanceId] = false;
            }
        }

        for (int cIdx = 0; cIdx < powerClusters.Count; cIdx++)
        {
            var cl = powerClusters[cIdx];
            int used = cl.EffectiveOutput - clusterRemaining[cIdx];
            powerClusters[cIdx] = cl with
            {
                UsedPower = used,
                IsOverloaded = totalDemand > powerClusters.Sum(p => p.EffectiveOutput)
            };
        }

        // Aggregate omnidirectional engine thrust across all 12 headings (edges + corners, no opposing cancellation)
        var thrustByHeading = new int[12];
        var countByHeading = new int[12];
        var engineOpenHeadingsMap = new Dictionary<string, bool[]>(StringComparer.OrdinalIgnoreCase);
        int totalPoweredEngines = 0;

        foreach (var (inst, def, cells) in workInstances)
        {
            if (!def.Capabilities.Contains("engine", StringComparer.OrdinalIgnoreCase)) continue;
            if (!corePoweredMap.GetValueOrDefault(inst.InstanceId)) continue;

            var mask = ComputeCoreOpenHeadings(grid.HullHexes, cells);
            bool anyOpen = false;
            for (int h = 0; h < 12; h++)
            {
                if (!mask[h]) continue;
                anyOpen = true;
                thrustByHeading[h] += def.ThrustPower;
                countByHeading[h]++;
            }

            if (!anyOpen)
            {
                corePoweredMap[inst.InstanceId] = false;
                continue;
            }

            engineOpenHeadingsMap[inst.InstanceId] = mask;
            totalPoweredEngines++;
        }

        // Pick strongest thrust axis radiating from the active orientation's stern downward direction
        int sternHeading = GetSternThrustHeading(grid.PreferredViewAngleDeg);
        int[] headingOffsets = { 0, -1, 1, -2, 2, -3, 3, -4, 4, -5, 5, 6 };
        int bestHeading = sternHeading;
        int bestThrust = 0;
        foreach (int offset in headingOffsets)
        {
            int h = ((sternHeading + offset) % 12 + 12) % 12;
            if (thrustByHeading[h] > bestThrust)
            {
                bestThrust = thrustByHeading[h];
                bestHeading = h;
            }
        }

        int alignedCount = bestThrust > 0 ? countByHeading[bestHeading] : 0;
        int offAxisCount = totalPoweredEngines - alignedCount;
        bool canMove = bestThrust > 0;
        float speed = canMove
            ? Math.Clamp(0.85f + (bestThrust / totalMass) * 3.8f, 0.55f, 4.5f)
            : 0f;

        float surveySpeed = 0f;
        int miningSlots = 0;
        int extractionSlots = 0;
        float miningMultSum = 0f;
        int miningCount = 0;
        float extractionMultSum = 0f;
        int extractionCount = 0;
        int synthesisCount = 0;
        int terraformingCount = 0;

        foreach (var (inst, def, _) in workInstances)
        {
            if (!corePoweredMap.GetValueOrDefault(inst.InstanceId)) continue;

            if (def.Capabilities.Contains("survey", StringComparer.OrdinalIgnoreCase))
            {
                surveySpeed += def.ScanSpeedMult;
            }
            if (def.Capabilities.Contains("mining", StringComparer.OrdinalIgnoreCase))
            {
                miningSlots += def.ProbeSlots;
                miningMultSum += def.YieldMult;
                miningCount++;
            }
            if (def.Capabilities.Contains("extraction", StringComparer.OrdinalIgnoreCase))
            {
                extractionSlots += def.ProbeSlots;
                extractionMultSum += def.YieldMult;
                extractionCount++;
            }
            if (def.Capabilities.Contains("synthesis", StringComparer.OrdinalIgnoreCase))
            {
                synthesisCount++;
            }
            if (def.Capabilities.Contains("terraforming", StringComparer.OrdinalIgnoreCase))
            {
                terraformingCount++;
            }
        }

        grid.InSystemSpeedSlotsPerSec = speed;
        grid.Stats = new ShipComputedStats
        {
            HullHexCount = hullCount,
            MaxHp = maxHp,
            TotalMass = totalMass,
            TotalPowerGenerated = powerClusters.Sum(p => p.EffectiveOutput),
            TotalPowerDemand = totalDemand,
            CorePoweredMap = corePoweredMap,
            PoweredHexes = poweredHexes,
            PowerClusters = powerClusters,
            PowerClusterLinks = powerClusterLinks,
            DominantThrustHeading = bestHeading,
            DominantThrustPower = bestThrust,
            AlignedEngineCount = alignedCount,
            OffAxisEngineCount = offAxisCount,
            EngineOpenHeadingsMap = engineOpenHeadingsMap,
            ComputedSpeedSlotsPerSec = speed,
            CanMove = canMove,
            HasPoweredSurveyCore = surveySpeed > 0f,
            SurveyScanSpeedMult = surveySpeed,
            PoweredMiningProbeSlots = miningSlots,
            PoweredExtractionProbeSlots = extractionSlots,
            MiningYieldMult = miningCount > 0 ? miningMultSum / miningCount : 1.0f,
            ExtractionYieldMult = extractionCount > 0 ? extractionMultSum / extractionCount : 1.0f,
            HasPoweredSynthesisCore = synthesisCount > 0,
            PoweredSynthesisCoreCount = synthesisCount,
            HasPoweredTerraformingCore = terraformingCount > 0,
            PoweredTerraformingCoreCount = terraformingCount
        };
    }

    private static bool AreCoreCellsAdjacent(
        List<HexCoord> aCells,
        List<HexCoord> bCells,
        out HexCoord linkA,
        out HexCoord linkB)
    {
        foreach (var a in aCells)
        {
            foreach (var b in bCells)
            {
                if (HexCoord.Distance(a, b) <= 1)
                {
                    linkA = a;
                    linkB = b;
                    return true;
                }
            }
        }
        linkA = default;
        linkB = default;
        return false;
    }

    public static int GetSternThrustHeading(int viewAngleDeg)
    {
        int step = (int)MathF.Round(viewAngleDeg / 30f);
        return ((HexCoord.DefaultThrustHeading - step) % 12 + 12) % 12;
    }

    public static bool ApplyHullPreset(
        HullGridState grid,
        GridCatalog catalog,
        ShipPresetDef preset,
        out string summary)
    {
        int totalOwned = grid.HullHexes.Count + grid.Inventory.GetItemCount("hull_hex");
        int targetCount = preset.Cells.Count;
        if (targetCount > totalOwned)
        {
            summary = $"Preset '{preset.Name}' needs {targetCount} total hull hexes (have {totalOwned}).";
            return false;
        }

        grid.PreferredViewAngleDeg = preset.ViewAngleDeg;
        grid.ActivePresetId = preset.Id;

        // Preserve permanent Command Core(s) and collect removable cores ordered by priority
        var permanentCores = new List<InstalledCoreInstance>();
        var removableCores = new List<InstalledCoreInstance>();

        foreach (var inst in grid.InstalledCores)
        {
            if (catalog.Cores.TryGetValue(inst.CoreId, out var def) && !def.Removable)
            {
                inst.Origin = HexCoord.Zero;
                inst.RotationStep = 0;
                permanentCores.Add(inst);
            }
            else
            {
                removableCores.Add(inst);
            }
        }

        removableCores.Sort((a, b) =>
        {
            int pa = GetPresetPlacementPriority(catalog, a.CoreId);
            int pb = GetPresetPlacementPriority(catalog, b.CoreId);
            int cmp = pa.CompareTo(pb);
            return cmp != 0 ? cmp : string.Compare(a.InstanceId, b.InstanceId, StringComparison.Ordinal);
        });

        grid.HullHexes.Clear();
        grid.HullHexes.Add(HexCoord.Zero);
        foreach (int[] cell in preset.Cells)
        {
            if (cell.Length >= 2)
            {
                grid.HullHexes.Add(new HexCoord(cell[0], cell[1]));
            }
        }

        int newSpare = Math.Max(0, totalOwned - grid.HullHexes.Count);
        if (newSpare > 0)
        {
            grid.Inventory.Items["hull_hex"] = newSpare;
        }
        else
        {
            grid.Inventory.Items.Remove("hull_hex");
        }

        grid.InstalledCores.Clear();
        grid.InstalledCores.AddRange(permanentCores);

        int reinstalledCount = 0;
        var stashedNames = new List<string>();
        int[] rotOrder = { 1, 4, 0, 2, 3, 5 };

        foreach (var inst in removableCores)
        {
            if (!catalog.Cores.TryGetValue(inst.CoreId, out var def))
            {
                grid.Inventory.UninstalledCores.Add(inst.CoreId);
                continue;
            }

            RecalculateStats(grid, catalog);
            var candidates = OrderCandidateOriginsForCore(grid, catalog, def, preset.ViewAngleDeg);
            bool placed = false;

            foreach (var origin in candidates)
            {
                foreach (int rot in rotOrder)
                {
                    if (CanPlaceCore(grid, catalog, def.Id, origin, rot, out _, out _))
                    {
                        grid.InstalledCores.Add(new InstalledCoreInstance
                        {
                            InstanceId = inst.InstanceId,
                            CoreId = inst.CoreId,
                            Origin = origin,
                            RotationStep = rot
                        });
                        reinstalledCount++;
                        placed = true;
                        break;
                    }
                }
                if (placed) break;
            }

            if (!placed)
            {
                grid.Inventory.UninstalledCores.Add(inst.CoreId);
                stashedNames.Add(def.ShortCode);
            }
        }

        RecalculateStats(grid, catalog);
        summary = stashedNames.Count == 0
            ? $"Applied {preset.Name} ({grid.HullHexes.Count} hexes, {reinstalledCount} core(s) fitted)."
            : $"Applied {preset.Name} ({grid.HullHexes.Count} hexes): {reinstalledCount} fitted, returned {string.Join("/", stashedNames)} to inventory.";
        return true;
    }

    public static string ExportHullPresetJson(HullGridState grid, int viewAngleDeg = 0)
    {
        var anchor = grid.InstalledCores.FirstOrDefault(c => c.CoreId == "command_core_mk1")?.Origin ?? HexCoord.Zero;
        var sorted = grid.HullHexes
            .Select(h => new HexCoord(h.Q - anchor.Q, h.R - anchor.R))
            .OrderBy(h => 2 * h.R + h.Q)
            .ThenBy(h => Math.Abs(h.Q))
            .ThenBy(h => h.Q)
            .Select(h => new[] { h.Q, h.R })
            .ToList();

        var dto = new ShipPresetDef
        {
            Id = $"custom_{sorted.Count}",
            Name = $"{sorted.Count}-Hex Custom Layout",
            HexCount = sorted.Count,
            ViewAngleDeg = viewAngleDeg,
            Cells = sorted
        };

        return JsonSerializer.Serialize(dto, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = true
        });
    }

    private static int GetPresetPlacementPriority(GridCatalog catalog, string coreId)
    {
        if (!catalog.Cores.TryGetValue(coreId, out var def)) return 9;
        if (def.Capabilities.Contains("power", StringComparer.OrdinalIgnoreCase)) return 0;
        if (def.Capabilities.Contains("engine", StringComparer.OrdinalIgnoreCase)) return 1;
        if (def.Cells.Count > 1) return 2;
        if (def.Capabilities.Contains("mining", StringComparer.OrdinalIgnoreCase)) return 3;
        if (def.Capabilities.Contains("extraction", StringComparer.OrdinalIgnoreCase)) return 4;
        if (def.Capabilities.Contains("survey", StringComparer.OrdinalIgnoreCase)) return 5;
        return 6;
    }

    private static List<HexCoord> OrderCandidateOriginsForCore(HullGridState grid, GridCatalog catalog, CoreDef def, int viewAngleDeg)
    {
        bool isPower = def.Capabilities.Contains("power", StringComparer.OrdinalIgnoreCase);
        bool isEngine = def.Capabilities.Contains("engine", StringComparer.OrdinalIgnoreCase);
        bool needsExterior = def.RequiresExterior;
        int sternHeading = GetSternThrustHeading(viewAngleDeg);
        float rotRad = viewAngleDeg * (MathF.PI / 180f);

        var existingPowerHexes = grid.InstalledCores
            .Where(c => catalog.Cores.TryGetValue(c.CoreId, out var cd) &&
                        cd.Capabilities.Contains("power", StringComparer.OrdinalIgnoreCase))
            .SelectMany(c => GetFootprintCells(catalog.Cores[c.CoreId], c.Origin, c.RotationStep))
            .ToList();
        bool hasPower = existingPowerHexes.Count > 0;

        bool CanPowerStern(HexCoord h) =>
            grid.HullHexes.Any(x =>
                x != HexCoord.Zero &&
                x != h &&
                HexCoord.IsThrustHeadingOpen(grid.HullHexes, x, sternHeading) &&
                HexCoord.Distance(h, x) <= Math.Max(1, def.PowerRange));

        Vector2 ScreenPos(HexCoord h) => h.ToPixel(Vector2.Zero, 1f, rotRad);

        return grid.HullHexes
            .OrderByDescending(h => isPower && hasPower && existingPowerHexes.Any(p => HexCoord.Distance(h, p) == 1) ? 1 : 0)
            .ThenByDescending(h => isPower && !hasPower && CanPowerStern(h) ? 1 : 0)
            .ThenByDescending(h => isPower && !HexCoord.IsThrustHeadingOpen(grid.HullHexes, h, sternHeading) ? 1 : 0)
            .ThenByDescending(h => isPower && hasPower && CanPowerStern(h) ? 1 : 0)
            .ThenByDescending(h => !isPower && grid.Stats.PoweredHexes.Contains(h) ? 1 : 0)
            .ThenByDescending(h => isPower ? ScreenPos(h).Y >= -0.05f ? 1 : 0 : 0)
            .ThenByDescending(h => isPower
                ? grid.HullHexes.Count(x => HexCoord.Distance(h, x) <= Math.Max(1, def.PowerRange))
                : 0)
            .ThenByDescending(h => isEngine && HexCoord.IsThrustHeadingOpen(grid.HullHexes, h, sternHeading) ? 1 : 0)
            .ThenByDescending(h => isEngine ? ScreenPos(h).Y : 0f)
            .ThenByDescending(h => needsExterior && IsExteriorHex(grid.HullHexes, h) ? 1 : 0)
            .ThenBy(h => HexCoord.Distance(HexCoord.Zero, h))
            .ThenBy(h => MathF.Abs(ScreenPos(h).X))
            .ThenBy(h => ScreenPos(h).Y)
            .ToList();
    }
}
