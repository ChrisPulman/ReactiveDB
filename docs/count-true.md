# Conditional counts

Use `countif(predicate)` or its alias `count_if(predicate)` to sum true values. True contributes one, false contributes zero, and NULL is ignored. Empty groups and groups containing only NULL return NULL. Results use signed 128-bit integers.

Both names support GROUP BY, DISTINCT, FILTER, and window frames. For example, `SELECT countif(i > 2) AS n FROM range(5) t(i)` returns 2. Wildcards and missing or multiple arguments are rejected.
