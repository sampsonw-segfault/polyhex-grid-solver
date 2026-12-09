# Polyhex Grid Solver

[![CI](https://github.com/sampsonw-segfault/polyhex-grid-solver/actions/workflows/ci.yml/badge.svg)](https://github.com/sampsonw-segfault/polyhex-grid-solver/actions/workflows/ci.yml)

A zero-dependency C# (.NET 8.0) axial hexagonal grid engine and constraint solver for modular hulls, rotatable polyhex components, adjacent power-cluster propagation, and 12-heading exterior thrust arcs.

## Key Features & Algorithms

- **Axial Hex Math (`HexCoord`)**: Flat-top/flat-bottom axial `(q, r)` geometry with cube rounding, 6-step clockwise rotation, horizontal reflection, and pixel round-trip transforms at arbitrary 30-degree view angles.
- **Graph Connectivity & Atomic Sliding (`ShipGridEngine`)**: BFS connectivity checks prevent hull fragmentation on tile removal or sliding. Moving a hull tile atomically carries any 1-hex module pod while blocking multi-hex splits and exterior-edge burial.
- **Polyhex Footprints & Atomic Swaps**: Multi-cell components validate hull containment, rotation, exterior exposure (`RequiresExterior`), self-overlapping shifts, and safe 1-hex swaps.
- **Adjacent Power Clusters**: Connected-component clustering over installed power modules (`distance <= 1`) scales effective output (`+15%` per extra core, capped at `+60%`) and propagation radius (`+1` for 2 cores, `+2` for 3+), with priority-sorted brownout allocation.
- **12-Heading Thrust Arcs**: Evaluates both flat hex edges and exposed vertices across a 12-direction compass without opposing-vector cancellation, selecting the strongest dominant thrust axis relative to hull orientation.
- **Auto-Configure Preset Solver**: Cycles 36 symmetric, connected hull presets across sizes 6-15 (`data/ship_presets.json`), conserving inventory tiles and greedily placing modules by cluster adjacency, power coverage, and stern thrust alignment.

## Project Structure

- `src/PolyhexGridSolver/` - Headless C# solver library (zero third-party dependencies)
- `samples/PolyhexGridSolver.Cli/` - Console demo inspecting starter stats, preset cycling, and JSON export
- `tests/PolyhexGridSolver.Tests/` - xUnit test suite covering presets, connectivity, power clusters, thrust arcs, and atomic moves
- `data/` - JSON module definitions (`cores.json`) and symmetric hull presets (`ship_presets.json`)

## Quickstart

```bash
dotnet test PolyhexGridSolver.sln --configuration Release
dotnet run --project samples/PolyhexGridSolver.Cli --configuration Release
```

## Example Usage

```csharp
using PolyhexGridSolver;

var catalog = GridCatalog.LoadFromDirectory("data");
var grid = ShipGridEngine.CreateStarterGrid(catalog);

Console.WriteLine($"Hull hexes: {grid.Stats.HullHexCount}");
Console.WriteLine($"Power: {grid.Stats.TotalPowerDemand}/{grid.Stats.TotalPowerGenerated} MW");
Console.WriteLine($"Dominant thrust: {grid.Stats.DominantThrustPower} ({HexCoord.ThrustHeadingNames[grid.Stats.DominantThrustHeading]})");

ShipGridEngine.TryCycleHullPreset(grid, catalog, presetIndex: null, out string summary);
Console.WriteLine(summary);
```

## License

[MIT](LICENSE)
