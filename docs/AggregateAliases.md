# Aggregate aliases

`kahan_sum` is an alias for `fsum`, using compensated floating-point addition. `variance_pop` is an alias for `var_pop`, and `var_sample` is an alias for `var_samp`. They ignore null inputs; empty inputs return null, and sample variance also returns null for a single value. Population variance of one value is zero.

These names support grouping, `DISTINCT`, `FILTER`, and supported window frames. List reductions are available as `list_kahan_sum`, `list_variance_pop`, and `list_var_sample`, or by passing the names to `list_aggregate`.
