# Coordinate transformations

ST_FlipCoordinates swaps X and Y. ST_Reverse reverses each vertex sequence while preserving component and ring order. Both preserve Z and M, empty geometries, and SQL nulls.

Activate these functions with `LOAD spatial` before querying. `INSTALL spatial` alone does not activate them. Invalid arity or operand types raise SQL format errors. See the [combined SQL examples](spatial-recovered.md).
