# Frame, aggregate, and recursive SQL witnesses

The executable [SQL conformance inventory](SqlConformance.md) includes ten paired examples for frame boundaries and exclusions (SQL-45–49), aggregate modifiers (SQL-50–51), and recursive common table expressions (SQL-52–54). The `SqlConformanceTests` test reads each row from the inventory and checks both its ordered result and its exception type against a fresh database.

The frame examples cover clipped preceding and following rows, empty frames, peer groups, and exclusion. The aggregate examples exercise distinct values and a filter. The recursive examples distinguish duplicate elimination from `UNION ALL` multiplicity and carry a second state column between iterations. Their rejected statements exercise invalid frame bounds or exclusion syntax, malformed aggregate modifiers, and invalid recursive shapes.

These are representative witnesses rather than an exhaustive grammar or performance guarantee. `SqlWindowExclusionTests`, `SqlWindowBoundsTests`, and `RecursiveUnionTests` cover additional cases, while `SqlConformanceFrameBenchmarks` measures the two frame shapes independently on generated rows.
