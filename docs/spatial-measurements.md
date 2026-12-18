# Planar spatial measurements

The spatial measurement binder accepts one managed geometry argument for `ST_Area`, `ST_Perimeter`, and `ST_Length`. It propagates null, rejects other input types and invalid argument counts, and returns null for unrecognized function names so another binder can handle them. The SQL expression dispatcher must connect the binder before these functions are available in queries.

Measurements use two-dimensional Cartesian coordinates: area sums polygon areas less holes, perimeter sums polygon boundaries including holes, and length sums linear components. Empty or noncontributing components measure zero. Units follow the input coordinates; no geodesic conversion is performed.
