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

## Membership and set operations

`list_has_any(left, right)` checks whether the lists share a non-null element. `list_has_all(left, right)` checks that every non-null right element occurs on the left. Duplicate right elements do not require duplicate left elements. Both ignore null elements and return null for a null list operand. Empty lists have no overlap. Every list contains all elements of an empty list.

`list_intersect(left, right)` returns distinct common non-null elements as a new read-only list in left encounter order. A null left list returns null. A null right list returns an empty list. Nested SQL lists compare structurally, including nulls inside nested lists. Numeric elements compare by SQL value across numeric CLR types. Text comparisons are case sensitive.

The aliases are `array_has_any`, `array_has_all` and `array_intersect`. `list_has` and `array_has` alias `list_contains`. Membership returns null for a null list or search element.

`array_position` aliases `list_position`. Both return the first one-based position or null for a missing element or a null input list. Searching for null finds the first null element. If you previously checked for position zero, use `IS NULL` instead.

Use `a && b` to test overlap, `a @> b` to test whether a contains every non-null element of b, and `a <@ b` for the reverse direction.

```sql
SELECT list_has_all([1,2,NULL], [2,2,NULL]); -- true
SELECT list_has_any([NULL], [NULL]); -- false
SELECT list_intersect([3,2,3,NULL,1], [1,3]); -- [3,1]
SELECT array_position([4,5,4], 4); -- 1
```
