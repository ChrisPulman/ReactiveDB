// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures immutable catalog capture without activation.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Atomic extension catalog")]
public class ExtensionAtomicCatalogBenchmarks : IAsyncDisposable
{
    /// <summary>Supported contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Database scoped dispatcher.</summary>
    private readonly StaticExtensionCommandDispatcher<object, object> _dispatcher = new(
        new([new("sample", Version, (Version, Version), [], [], ([], [], []), static _ => new object())]),
        Version,
        static (_, _) => ValueTask.FromResult(new object()),
        static _ => ValueTask.CompletedTask);

    /// <inheritdoc />
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return _dispatcher.DisposeAsync();
    }

    /// <summary>Materializes the captured catalog.</summary>
    /// <returns>Captured row count.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int Capture() => _dispatcher.CaptureCatalog().Length;
}
