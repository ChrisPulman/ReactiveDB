# Statistics over timestamp instants

`median`, `quantile_cont` and `mad` accept `TIMESTAMPTZ` values. They compare and interpolate UTC instants, so different offsets do not change the result. Continuous quantiles and median return a timestamp with time zone at UTC. Median absolute deviation returns an `INTERVAL` with elapsed days and residual microseconds, with no calendar months.

For timestamps `2024-01-01 02:00:00+02` and `2024-01-01 04:00:00+01`, the median and the continuous 0.5 quantile are `2024-01-01 01:30:00+00`. Their median absolute deviation is 90 minutes.

These overloads share the existing grouped, `DISTINCT`, `FILTER`, window, list and named `list_aggregate` paths. Null observations are ignored; an empty sample returns null. A singleton has its own instant as median and zero deviation. Fraction lists retain order and duplicates, and ordered-set continuous percentiles support descending order.

The implementation operates on UTC ticks without timezone conversion or host timezone data. The deviation uses the existing interval rounding to microseconds. Extended timestamp carriers and infinite timestamp interpolation remain outside these overloads.
