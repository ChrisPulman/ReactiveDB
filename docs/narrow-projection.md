# Streaming sensor projections

For a streaming query such as `SELECT sensor_id, reading FROM measurements`, the scalar projector stores one or two values directly in a retained row. The query shares a case-insensitive column index across the rows. Each result has its own fields, so advancing the enumerator does not overwrite earlier results. Values themselves keep the usual SQL ownership rules. The projector does not deep-copy nested values.

Set-operand conversions, shared conditional fields and wider projections use the general result buffer. Sorting and materializing operations can have other costs. Enumerating `Values` creates an iterator for the compact row. Use named lookup when only one field is needed.

## Reproduce the comparison

```sh
dotnet run -c Release -f net11.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter '*NarrowProjectionBenchmarks*' --inProcess --warmupCount 2 --iterationCount 6 --iterationTime 150
```

The benchmark binds the same two selectors once and returns a retained row containing a string and a null. In a local Windows x64 .NET 11 run, the array-backed projection allocated 72 bytes per row and averaged 28.91 ns. The inline projection allocated 40 bytes and averaged 15.36 ns. The 32-byte difference excludes input boxing, query planning, I/O and subsequent enumeration. The host was also running builds. Repeat on the deployment platform before making a throughput estimate.
