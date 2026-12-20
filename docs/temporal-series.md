# Calendar series sources

`range(start, stop, step)` and `generate_series(start, stop, step)` accept date or timestamp endpoints and an interval step. Dates promote to midnight timestamps. All three temporal arguments are required. `range` excludes the ending bound; `generate_series` includes it when reached exactly.

```sql
SELECT * FROM generate_series(
    DATE '2024-01-31', DATE '2024-03-31', INTERVAL 1 MONTH
) AS calendar(instant);
```

This returns January 31, February 29 and March 29 as timestamps. Calendar months apply to the preceding value, followed by days and elapsed microseconds. Negative steps generate descending series. A step with zero magnitude or components of opposing signs is rejected. An argument evaluating to NULL produces no rows. Endpoints must be finite dates or timestamps supported by the runtime.

Sources stream lazily and support aliases, joins, filtering, aggregation, cancellation and limits. Iteration stops when advancing would exceed the timestamp representation.

See [per-row calendar series](SqlExtendedLiterals.md#calendar-series-per-input-row) for correlated bounds, descending steps and ordinality in lateral joins.
