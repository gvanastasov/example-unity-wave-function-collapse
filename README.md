# Example WFC Quad Terrain Generator in Unity

This repository contains a Unity project focused on a Wave Function Collapse
(WFC) terrain generator built around quad tiles.

![example-unity-wfc](.github/example-unity-wfc.gif)

The generator learns adjacency rules from a small example pattern using four tile
types: Water, Sand, Grass, and Mountain. It then collapses a larger grid while
respecting those learned constraints. The project also includes stepwise
visualization, a custom inspector tile painter, and a runtime stats GUI so you can
inspect how WFC progresses.

## About

The WFC workflow starts by reading an example pattern (`W`, `S`, `G`, `M`) and
building directional adjacency rules from observed neighbors.

Each output cell begins with all possible tile states. The solver repeatedly
selects a low-entropy cell, collapses it to one tile (weighted by sample
frequency), then propagates constraints to neighbors until the map is solved or a
contradiction is found.

Generation supports retries across attempts, so failed collapses can restart with a
different random sequence.

## Features

- Configurable output grid size and spacing
- Example-driven WFC rule learning from text pattern data
- Four-tile workflow: Water, Sand, Grass, Mountain
- Weighted tile selection based on frequency in the source example
- Propagation-based constraint solving with contradiction detection
- Retry loop with adjustable max attempts
- Optional deterministic seed for reproducible outputs
- Stepwise collapse/propagation visualization in Play Mode
- Runtime debug coloring for focus, propagation, constrained, and contradiction states
- Runtime stats GUI with phase, attempts, collapse counts, propagation counts, and duration
- Custom inspector controls for generation, stepwise run, and rule printout
- Clickable tile painter in inspector to author `examplePattern` visually

## WFC Algorithm

At a high level, the generator does this:

1. Parse the example pattern into tile IDs.
2. Learn directional adjacency masks from neighboring sample cells.
3. Initialize each output cell with all possible tile states.
4. Select a cell with lowest entropy (fewest valid possibilities).
5. Collapse the selected cell to one tile using weighted random choice.
6. Propagate constraints to neighbors by reducing invalid states.
7. Continue until all cells are collapsed, or restart on contradiction.

This creates terrain layouts that follow local patterns from your example while
still producing varied maps.

## Notes

`allowUnobservedAdjacency` controls how strict the learned rules are when a
direction has no observed neighbors in the sample. Enabling it makes generation
more permissive; disabling it keeps adjacency tighter to the source pattern.

If you want stronger macro-shapes (for example strict islands, fixed borders, or
region quotas), add explicit global constraints in addition to local WFC
adjacency rules.
