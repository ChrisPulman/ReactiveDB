# Ordered aggregate pages

Grouped queries with ORDER BY retain at most LIMIT + OFFSET completed output
rows for their final sort. For example:

```sql
SELECT category, COUNT(*) AS n
FROM events
GROUP BY category
ORDER BY n DESC, category NULLS LAST
LIMIT 10 OFFSET 5;
```

All groups must still be accumulated before final results are known. Aggregate
state, including list-valued aggregates, is not bounded by the output limit.
The final output heap retains only the best prefix, then sorts that prefix and
skips OFFSET rows. Bounds use wide arithmetic, including maximum integer limits.

Ordering uses the existing SQL comparisons and null placement. Equal keys keep
the order in which groups complete. Generated projections are evaluated once per
accepted group before retention, so discarded groups still advance sequences.
HAVING filters groups before the heap. Cancellation is observed while scanning,
completing groups, retaining outputs, and publishing the page.

DISTINCT and window queries continue through their respective complete-output
stages. Queries without a finite limit retain all completed groups.
