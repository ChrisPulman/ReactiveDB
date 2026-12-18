// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures extension dispatch probing and command parsing allocations.</summary>
[MemoryDiagnoser]
public class SqlExtensionCommandBenchmarks
{
    /// <summary>Probes an ordinary query without parsing extension syntax.</summary>
    /// <returns>Whether the SQL is an extension command.</returns>
    [Benchmark]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public bool Unrelated() => SqlExtensionCommand.TryParse("SELECT i FROM range(1024) r(i)", out _);

    /// <summary>Parses combined installation with leading and nested trivia.</summary>
    /// <returns>The parsed extension name, materializing the result.</returns>
    [Benchmark]
    public string CommentedCombined()
    {
        _ = SqlExtensionCommand.TryParse("/* lead /* nested */ end */ INSTALL /* install */ AND LOAD 'spatial'; -- end", out var command);
        return command!.Name;
    }
}
