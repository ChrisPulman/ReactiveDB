// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures exact immutable scalar registry dispatch.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Scalar dispatch")]
public class ScalarDispatchRegistryBenchmarks
{
    /// <summary>Captured registry snapshot.</summary>
    private readonly ScalarDispatchRegistry _registry = new ScalarDispatchRegistry([]).Register(
                [
            new ScalarDispatchRegistry.Entry(
                "identity",
                new BoundScalarFunction([typeof(int)], typeof(int), static (values, _) => values[0], ScalarNullHandling.Strict, ScalarVolatility.Immutable),
                ["value"],
                [])
        ],
        false);

    /// <summary>Resolves and materializes an exported scalar result.</summary>
    /// <returns>Scalar result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Invoke() => _registry.Invoke("identity", [int.MaxValue], [null], CancellationToken.None);
}
