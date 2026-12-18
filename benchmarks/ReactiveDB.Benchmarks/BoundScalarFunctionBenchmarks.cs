// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures direct bound scalar execution and materializes its result.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Null handling = {_bound.NullHandling}")]
public class BoundScalarFunctionBenchmarks
{
    /// <summary>Reusable immutable binding.</summary>
    private readonly BoundScalarFunction _bound = new([typeof(int)], typeof(int), static (values, _) => values[0], ScalarNullHandling.Strict, ScalarVolatility.Immutable);

    /// <summary>Invokes the bound function and returns its materialized scalar.</summary>
    /// <returns>Scalar result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Invoke() => _bound.Invoke([int.MaxValue], CancellationToken.None);
}
