# SQL comment normalization performance

Normalization checks for possible comment openers before allocating a copy. Text without `--` or `/*` returns the original string; possible openers still go through the existing quote-aware, nested-comment parser. This preserves character offsets and the existing handling of malformed input.

The experiments recorded in [issue #337](https://github.com/ChrisPulman/ReactiveDB/issues/337) used Windows x64, .NET 11, BenchmarkDotNet 0.15.8 in process, three warmups and eight 150 ms iterations on a shared host. These are isolated normalization measurements, not end-to-end query timings:

| Statement | Previous mean | Guard mean | Previous bytes | Guard bytes |
| --- | ---: | ---: | ---: | ---: |
| Simple filtered SELECT | 95.65 ns | 4.08 ns | 120 | 0 |
| 128 selected columns | 3099.40 ns | 57.11 ns | 2664 | 0 |
| Arithmetic | 149.56 ns | 25.24 ns | 136 | 0 |
| Quoted marker and arithmetic | 128.90 ns | 138.14 ns | 128 | 128 |
| Nested block and line comments | 78.89 ns | 84.40 ns | 88 | 88 |

The end-to-end `SqlCommentsBenchmarks` materialize plain, long projection, arithmetic and commented queries. Measure those separately before setting release thresholds; shared-host variation and the additional parser work affect results.
