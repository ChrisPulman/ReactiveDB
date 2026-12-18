// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable catalog projection without factory activation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Extension catalog projection")]
public class ExtensionCatalogBenchmarks
{
    /// <summary>Selected extension identity.</summary>
    private const string ExtensionId = "sample";

    /// <summary>Selected static metadata.</summary>
    private readonly StaticExtensionDescriptor<string, string>[] _plan =
    [
        new(ExtensionId, "1.0.0+build", ("1.0.0", "2.0.0"), [], [], ([], [], ["scalar"]), static context => context),
    ];

    /// <summary>Safe captured outcomes.</summary>
    private readonly Dictionary<string, ExtensionCatalogFailure> _failures = [];

    /// <summary>Materializes a catalog snapshot.</summary>
    /// <returns>Materialized row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Capture() => _plan.CaptureCatalog([ExtensionId], [ExtensionId], _failures).Length;
}
