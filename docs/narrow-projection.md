# Streaming sensor projections

For a streaming query such as `SELECT sensor_id, reading FROM measurements`, the scalar projector stores one or two values directly in a retained row. The query shares a case-insensitive column index across the rows. Each result has its own fields, so advancing the enumerator does not overwrite earlier results. Values themselves keep the usual SQL ownership rules. The projector does not deep-copy nested values.

Set-operand conversions, shared conditional fields and wider projections use the general result buffer. Sorting and materializing operations can have other costs. Enumerating `Values` creates an iterator for the compact row. Use named lookup when only one field is needed.

## Reproduce the comparison

```sh
dotnet run -c Release -f net11.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*NarrowProjectionBenchmarks*' --inProcess --warmupCount 2 --iterationCount 6 --iterationTime 150
```

The benchmark binds the same two selectors once and returns a retained row containing a string and a null. In a local Windows x64 .NET 11 run, the array-backed projection allocated 72 bytes per row and averaged 28.91 ns. The inline projection allocated 40 bytes and averaged 15.36 ns. The 32-byte difference excludes input boxing, query planning, I/O and subsequent enumeration. The host was also running builds. Repeat on the deployment platform before making a throughput estimate.

## Full scan comparison

The existing performance harness checks the result of `SELECT id, amount FROM orders WHERE amount > 0`. Build `benchmarks/ReactiveDB.PerformanceGate` in Release for net11.0 and pass `measure short NonselectiveScan/1024 NonselectiveScan/16384` to the resulting executable. Compare the same harness on baseline and candidate.

The table shows medians per query from two runs of nine samples per revision, eight queries per sample, in baseline, candidate, candidate, baseline order. The baseline used the library and benchmark sources from `bed4da13`. These local Windows x64 measurements include concurrent build activity.

| Rows | Baseline bytes | Inline bytes | Baseline time | Inline time |
| ---: | ---: | ---: | ---: | ---: |
| 1,024 | 100,008 | 67,240 | 0.754 ms | 0.712 ms |
| 16,384 | 1,205,928 | 681,640 | 12.048 ms | 10.126 ms |

Both sizes saved exactly 32 bytes per returned row. These measurements cover this scan only. The full CI performance suite remains the release check.
