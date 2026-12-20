// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the cost of projecting a sensor identifier and reading without boxing inputs.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Two-column sensor projection")]
public class NarrowProjectionBenchmarks
{
    /// <summary>Bound selectors shared by both projection strategies.</summary>
    private readonly SqlRowProjector<string> _projector = new(
        ["sensor", "reading"],
        new(StringComparer.OrdinalIgnoreCase) { ["sensor"] = static i => i, ["reading"] = static _ => null });

    /// <summary>Allocates a row and a separate value array.</summary>
    /// <returns>The retained result.</returns>
    [Benchmark(Baseline = true)]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object Buffered() => _projector.Project("a");

    /// <summary>Stores both fields in the row.</summary>
    /// <returns>The retained result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object InlineFields() => _projector.ProjectScan("a", null);
}
