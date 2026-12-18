// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures scoped asynchronous activation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Async extension activation")]
public class ExtensionAsyncBenchmarks
{
    /// <summary>Reusable policy.</summary>
    private readonly ExtensionHostPolicy _policy = new([], new Dictionary<string, string>(), 1, 1);

    /// <summary>Materializes an asynchronous factory result.</summary>
    /// <returns>Factory value.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<int> Activate() => _policy.ActivateAsync([], [], 1, static (_, _) => ValueTask.FromResult(1), CancellationToken.None);
}
