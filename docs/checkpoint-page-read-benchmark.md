# Checkpoint page read benchmark

`CheckpointPageReadBenchmarks.ReadPage` reads the first page from an in-memory, checksummed checkpoint fixture. Global setup constructs the page and global cleanup disposes the stream. The benchmark class must remain unsealed so BenchmarkDotNet can generate its runner.

To check discovery and invocation on each target framework:

```powershell
dotnet build ReactiveDB.slnx -c Release -m:1 -warnaserror -nr:false
dotnet run --no-build --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --filter '*CheckpointPageReadBenchmarks*' --job Dry --inProcess
dotnet run --no-build --project benchmarks/ReactiveDB.Benchmarks -c Release -f net11.0 -- --filter '*CheckpointPageReadBenchmarks*' --job Dry --inProcess
```

On 18 December 2026, both dry runs executed one benchmark on Windows 11 x64 with BenchmarkDotNet 0.15.8. The single observed values were 13.04 ms on .NET 10.0.14 and 6.803 ms on .NET 11.0.0. These cold-start dry runs validate execution only; they are not reliable performance comparisons. BenchmarkDotNet reported the expected short-iteration warning for this smoke check.
