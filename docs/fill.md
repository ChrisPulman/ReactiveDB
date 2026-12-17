# FILL

FILL(value) OVER (ORDER BY coordinate) replaces missing numeric samples with linear interpolation and extrapolates at the partition edges. One ordering expression is required. Null coordinates and partitions with fewer than two distinct non-null sample coordinates retain nulls. Window frame bounds do not limit interpolation. An ordering expression may also appear inside FILL(value ORDER BY coordinate).

Each execution caches value and coordinate expressions once per partition, builds a distinct ordered anchor index, and uses binary search for missing samples. The cache belongs to the execution and observes cancellation.
