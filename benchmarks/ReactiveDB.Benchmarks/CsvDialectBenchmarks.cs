// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures cancellable formatting for large CSV fields.</summary>
[MemoryDiagnoser]
public class CsvDialectBenchmarks
{
    /// <summary>Input spanning several formatting blocks.</summary>
    private static readonly string?[][] Rows = [[new string('x', 65_536), new string('"', 65_536)]];

    /// <summary>Formats plain and escaped fields with cancellation checks.</summary>
    /// <returns>The number of records written.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> LargeFields() => Csv.WriteAsync(Rows.ToAsyncEnumerable(), TextWriter.Null, CsvOptions.Default, CancellationToken.None);
}
