// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures instance scoped SQL extension dispatch.</summary>
[MemoryDiagnoser]
public class StaticExtensionCommandDispatcherBenchmarks
{
    /// <summary>Selected engine contract version.</summary>
    private const string Version = "1.0.0";

    /// <summary>Parses and executes a static load, then materializes its published result.</summary>
    /// <returns>The loaded service count.</returns>
    [Benchmark]
    public async Task<int> Load()
    {
        var registry = new StaticExtensionRegistry<object, object>([new("sample", Version, (Version, Version), [], [], ([], [], []), static _ => new object())]);
        await using var dispatcher = new StaticExtensionCommandDispatcher<object, object>(registry, Version, static (_, _) => ValueTask.FromResult(new object()), static _ => ValueTask.CompletedTask);
        _ = await dispatcher.TryExecuteAsync("INSTALL AND LOAD sample", CancellationToken.None);
        return dispatcher.Loaded.Count;
    }
}
