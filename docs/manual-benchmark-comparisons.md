# Manual benchmark comparisons

Run the **Benchmarks** workflow manually on each comparison commit. It has no push
or pull request trigger and accepts no arbitrary command arguments. The fixed
ShortRun suite measures CSV reads, transactional inserts, ordered aggregation,
equality joins and journal recovery. Each existing benchmark materializes its result
and enables MemoryDiagnoser.

Download the artifact named with the commit and run ID. It contains the exact
commit, SDK information, CPU/host details, discovered names, executed count and
BenchmarkDotNet Markdown and full JSON reports. Markdown includes Mean, Error and
Allocated; JSON preserves statistics (including StandardError) and memory data.
Discovery must match each of the five filters exactly once, and every JSON result
must contain a positive measurement count. Failed or empty runs fail the job while
still uploading available diagnostic evidence.

Compare Mean, Error and Allocated for identical methods across runs. Hosted CPU
models and contention can vary: check host metadata, repeat measurements and treat
overlapping error ranges cautiously. ShortRun is a repeatable screening preset;
use controlled hardware for release performance claims. The workflow records the
resolved SDK because the supported SDK channels advance over time.

Filter discovery alone can be run without executing measurements:

```text
dotnet run --project benchmarks/ReactiveDB.Benchmarks -c Release -f net10.0 -- --list flat --filter 'ReactiveDB.Benchmarks.CsvQueryBenchmarks.Query' 'ReactiveDB.Benchmarks.SqlWriteBenchmarks.Aligned' 'ReactiveDB.Benchmarks.OrderedAggregateBenchmarks.OrderedFirst' 'ReactiveDB.Benchmarks.JoinBenchmarks.Equality' 'ReactiveDB.Benchmarks.JournalGuardBenchmarks.ReplayAsync'
```

Argument semantics and report formats follow the official
[console arguments](https://benchmarkdotnet.org/articles/guides/console-args.html)
and [exporters](https://benchmarkdotnet.org/articles/configs/exporters.html) guides.

The C# helper refuses to reuse a nonempty comparison directory. Move the previous
artifact directory elsewhere before rerunning locally. Validate its rejection guard
with `dotnet run --file scripts/BenchmarkComparison.cs -- --self-test`.

For verified end-to-end read, write, join, aggregation and recovery workloads across two dataset sizes, see [End-to-end benchmark workloads](end-to-end-benchmarks.md).

## Scalar token boundaries

Use this local microbenchmark to compare the bounded scalar grammar with the
scanner shared by expression parsing and alias detection.

```console
dotnet run -c Release -f net10.0 --project benchmarks/ReactiveDB.Benchmarks -- --filter "*SqlScalarTokenBenchmarks*" --job short --inProcess
```

Each operation walks an expression containing shifts, casts, arithmetic, a
qualified column, an exponent and a string literal. On a shared Windows x64
machine the .NET 10 short run measured 784 bytes per walk for the grammar and
480 bytes for the scanner. The means were 1,488 ns and 926 ns respectively.
Timing uncertainty overlapped, so use the allocation results for this comparison
and repeat on dedicated hardware before setting latency targets.

The scanner handles common ASCII tokens directly. Unicode continuations,
quoted text, qualified names and complex numeric forms use the same bounded
grammar as before. `SqlScalarTokenTests` compares token boundaries for printable
ASCII pairs and representative longer inputs.
