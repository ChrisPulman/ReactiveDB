# Equal width histogram bins

`equi_width_bins(min, max, count[, nice])` returns ascending upper boundaries. Integer bounds use signed 64-bit output with 128-bit scaled interpolation; repeated integer boundaries are removed. Floating point bounds use reverse interpolation to preserve precision, including ranges whose subtraction overflows.

Enable `nice` to choose nearby decimal steps and round the upper bound. The requested count is approximate with nice rounding. Null arguments return null. Invalid bounds, nonpositive counts, and requests above one million bins raise a format error. Equal bounds return one boundary.

For example, `equi_width_bins(0.1, 2.7, 4, true)` yields `[0.5, 1, 1.5, 2, 2.5, 3]`. Integer interpolation `equi_width_bins(0, 1734, 10, false)` yields `[173, 346, 520, 693, 867, 1040, 1213, 1387, 1560, 1734]`.

For dates and timestamps, the upper bound determines the result type. Exact interpolation uses Unix microseconds. Rounded interpolation uses calendar components and can extend beyond the upper bound. Offset timestamps are evaluated in UTC. A rounded value outside the .NET calendar range raises a range error.

```sql
SELECT equi_width_bins(DATE '1992-01-01', DATE '2000-01-01', 2, true);
-- [1996-01-01, 2000-01-01]
```
