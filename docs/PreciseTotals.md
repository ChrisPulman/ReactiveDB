# Compensated totals

fsum and sumkahan sum numeric inputs with Kahan compensation. favg divides the compensated total by the accepted non-null count. Results are doubles.

geometric_mean and geomean average natural logarithms with compensation and exponentiate the result. Inputs must be positive.

These functions work with grouping, window frames and list reductions such as list_fsum, list_favg and list_geometric_mean. Null inputs are ignored; empty or all-null aggregates return null. Results depend on input order because floating arithmetic is finite.
