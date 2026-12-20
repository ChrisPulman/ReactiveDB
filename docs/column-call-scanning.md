# Column operation scanning

`SqlColumns` locates `COLUMNS` and `UNPACK` calls through a bounded span scan in both expression expansion and argument splicing. The scan preserves original character positions, invariant case-insensitive keywords, Unicode word boundaries, and whitespace before opening parentheses. SQL strings and double-quoted identifiers, including doubled quote escapes, are skipped. Unterminated quoted text is left for the parser to validate.

The scanner examines each character a bounded number of times and does not allocate token objects or initialize a regular expression. Other expression regexes and their timeout policies are unchanged.

Keyword recognition preserves the former invariant regex casing, including the Kelvin sign as the final `K` in `UNPACK`. Unicode join controls continue to prevent a keyword boundary.

`ColumnCallScannerTests` covers the exact lambda-selection regression, full and shorthand splices, quoted text, offsets, malformed cursors, and a long sequence of near-matches. It also compares tokens against the former regex for compatible input. `ColumnCallScannerBenchmarks` compares both scanners using identical input and checksum validation, and materializes the lambda query result separately. Run its scanner benchmarks with the `*ColumnCallScannerBenchmarks*` filter; results depend on runtime and input size.

## Verification

On Windows x64, the Release solution build passed with warnings treated as errors and no warnings or errors. All 6,542 TUnit tests passed without skips on both net10.0 and net11.0. The coverage MCP reported exact ReactiveDB coverage of 28,433/28,433 lines and 22,820/22,820 branches on net10.0, and 28,330/28,330 lines and 22,896/22,896 branches on net11.0. `SqlColumnCalls` covered 40/40 lines and 44/44 branches on both frameworks.

A BenchmarkDotNet 0.15.8 ShortRun using the in-process toolchain on .NET 10.0.14 produced these scanner means:

| Fragment repetitions | Former regex | Span scan | Span / regex |
| --- | ---: | ---: | ---: |
| 1 | 1.120 µs | 0.361 µs | 0.32 |
| 10,000 | 9.828 ms | 3.042 ms | 0.31 |

Both scanners passed the identical-token checksum check. All six benchmark cases completed, including the materialized lambda query. The query benchmark uses the same query for both parameter values; repetitions apply only to the scanner input. These three-iteration measurements came from a shared machine and have wide confidence intervals, so they are indicative measurements rather than a performance gate.

Reproduce the benchmark after a Release build:

```powershell
dotnet run --no-build --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*ColumnCallScannerBenchmarks*' --job Short --inProcess
```
