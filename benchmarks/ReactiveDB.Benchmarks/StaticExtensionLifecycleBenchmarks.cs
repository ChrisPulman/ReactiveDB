// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures rooted extension activation and immutable dispatch publication.</summary>
[MemoryDiagnoser]
public class StaticExtensionLifecycleBenchmarks
{
    /// <summary>Loads a dependency and materializes the published service count.</summary>
    /// <returns>The published dispatch count.</returns>
    [Benchmark]
    public async Task<int> Activate()
    {
        await using var lifecycle = new StaticExtensionLifecycle<string, string>(
            ["dependency", "root"],
            static name => name,
            static name => name == "root" ? ["dependency"] : [],
            static (name, _) => ValueTask.FromResult(name),
            static _ => ValueTask.CompletedTask);
        await lifecycle.ExecuteAsync("root", true, true, CancellationToken.None);
        return lifecycle.Loaded.Count;
    }
}
