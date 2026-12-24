# Percentage LIMIT

`LIMIT 25%` and `LIMIT 12.5% OFFSET 3` return a percentage of the completed query result. The row count is truncated toward zero and calculated before OFFSET. OFFSET skips rows before returning that many rows, capped by the rows remaining.

Filtering, projection, DISTINCT, grouping, window evaluation and ordering finish before the percentage is calculated. Set operations support percentage pagination on their final result and on parenthesized operands. Percentages must be between zero and 100 inclusive.

Percentages strictly between zero and 100 count all completed rows and buffer only the suffix after OFFSET in pooled blocks of 256 rows. The percentage uses the full count. Before returning the first row, the operator releases whole blocks beyond the page. It returns the remaining blocks as the reader advances or is disposed. Peak storage still grows with the suffix and excludes any upstream sort or grouping buffers. The endpoints use ordinary pagination, so `LIMIT 0%` and `LIMIT 100%` need no extra buffer.

Ordinary streaming scans distinguish an explicit `LIMIT 2147483647` from an omitted limit, `LIMIT ALL` or `LIMIT 100%`. The latter use a 64-bit streaming allowance. A fractional limit counts the skipped prefix and the retained suffix together in 64 bits. The retained suffix remains subject to `buffer_max_rows` and 32-bit buffer indexing. Explicit row counts and offsets still accept values through 2,147,483,647.

## Buffer measurements

The Windows x64 run on 24 December 2026 used BenchmarkDotNet in process on a
Core i7-12650H with five warmups and 15 measured iterations. Both implementations
scanned 65,536 references, skipped the same prefix before storage and returned
16,384 references. Times show mean and reported error per operation.

| Target | Offset | List time (µs) | Pooled time (µs) | List allocation (KB) | Pooled allocation (KB) |
| --- | ---: | ---: | ---: | ---: | ---: |
| .NET 10 | 0 | 864.8 ± 17.60 | 671.4 ± 13.65 | 1025.79 | 4.17 |
| .NET 10 | 49,152 | 240.3 ± 10.14 | 284.3 ± 19.97 | 256.55 | 1.12 |
| .NET 11 | 0 | 837.9 ± 40.41 | 518.8 ± 22.31 | 1026.03 | 4.17 |
| .NET 11 | 49,152 | 215.4 ± 4.90 | 228.3 ± 1.86 | 256.56 | 1.12 |

Pooling reduced managed allocations by about 99.6% in all four comparisons.
It was faster for the full input and slower for the smaller suffix. The engine
keeps pooling to limit allocation pressure. These measurements isolate buffer
operations with a warmed pool. They exclude query execution and overlap with
other build activity, so repeat them on the deployment hardware before sizing
a workload.
