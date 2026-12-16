# List slices and integer lists

`list_slice(list, begin, end[, step])` and `array_slice` return read-only copies. Positions are one-based and both bounds are inclusive. Negative positions count from the end (`-1` is the last item). The default step is 1; negative steps traverse backwards. A zero step is rejected. Bounds are clamped to the list; a start beyond the traversal boundary returns an empty list. Null arguments return null.

`range(stop)`, `range(start, stop[, step])` return integer lists excluding the stop. `generate_series` accepts the same arguments and includes the stop when reached. Start defaults to zero and step defaults to one. A direction that cannot reach the stop returns an empty list. Integer overflow terminates the sequence safely. Result length is checked before allocation; results exceeding the runtime array length limit are rejected.

```sql
SELECT list_slice([10,20,30,40], -1, 1, -2); -- [40,20]
SELECT range(1, 6, 2); -- [1,3,5]
SELECT generate_series(1, 5, 2); -- [1,3,5]
```
