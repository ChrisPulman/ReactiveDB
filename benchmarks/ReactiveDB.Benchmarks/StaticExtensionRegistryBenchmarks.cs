// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable static extension graph validation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Static extension registry: two descriptors")]
public class StaticExtensionRegistryBenchmarks
{
    /// <summary>Initial engine contract.</summary>
    private const string InitialVersion = "1.0.0";

    /// <summary>Validated application descriptor registry.</summary>
    private readonly StaticExtensionRegistry<string, string> _registry = new([
        new("base", InitialVersion, (InitialVersion, "2.0.0"), [], ["scalar:f(INTEGER)"], ([], [], []), static s => s),
        new("dependent", InitialVersion, (InitialVersion, "2.0.0"), ["base"], ["scalar:f(VARCHAR)"], ([], [], []), static s => s),
    ]);

    /// <summary>Validates the graph and materializes the complete plan.</summary>
    /// <returns>Planned descriptor count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Plan() => _registry.CreatePlan(InitialVersion).Length;
}
