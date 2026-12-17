// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures Unicode code point and grapheme functions.</summary>
[MemoryDiagnoser]
public class TextCodeBenchmarks
{
    /// <summary>Materializes code points and grapheme counts.</summary>
    /// <returns>Query result.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task<IReadOnlyDictionary<string, object?>[]> CodePoints() =>
        new Database().Current.QuerySql("SELECT ascii('😀'), unicode('Ω'), chr(128512), length_grapheme('é👩‍💻') FROM range(1000)", CancellationToken.None).ToArrayAsync().AsTask();
}
