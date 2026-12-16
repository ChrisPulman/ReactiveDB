# List ordering and distinct values

List functions return new read-only lists and leave their input unchanged.

- `list_sort(list [, 'ASC' | 'DESC' [, 'NULLS FIRST' | 'NULLS LAST']])` sorts ascending with nulls last by default.
- `list_reverse_sort(list [, 'NULLS FIRST' | 'NULLS LAST'])` sorts descending with nulls last by default.
- `list_grade_up(list [, direction [, null_order]])` returns the one-based positions that would sort the list. It accepts the same options as `list_sort`. Equal elements keep their original order. The aliases are `array_grade_up` and `grade_up`.
- `list_distinct(list)` removes duplicates and nulls, retaining first occurrence order.
- `list_unique(list)` counts distinct non-null values.

Each function has an `array_` alias. Null operands or null ordering options return null. Invalid arity, ordering options and scalar operands are rejected. Comparisons use SQL numeric and text semantics.

```sql
SELECT list_sort([2, NULL, 1, 2], 'DESC', 'NULLS FIRST') AS ordered,
       list_distinct([2, NULL, 1, 2]) AS items,
       list_unique([2, NULL, 1, 2]) AS total
```

The result is `[NULL, 2, 2, 1]`, `[2, 1]` and `2`.

For example, `SELECT list_grade_up([30,10,20,10])` returns `[2,4,3,1]`. Both tens come before twenty, and the earlier ten appears first.

## Measurement

Run BenchmarkDotNet with `--filter "*.ListFunctionBenchmarks.*" --job short --inProcess`. Each operation binds one query over a mapped array of 1,024 distinct integers. In a three-iteration Windows x64 .NET 10 run, replacing repeated scans with hash lookups reduced the mean time for `list_distinct` from 11.39 ms to 76.85 µs and allocations from 134.92 KiB to 118.23 KiB. Inputs with many repeated values can behave differently.
