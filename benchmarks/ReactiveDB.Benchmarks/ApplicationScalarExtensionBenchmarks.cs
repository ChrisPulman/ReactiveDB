// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures the direct adapter and SQL execution for application scalar functions.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Application scalar SQL dispatch")]
public class ApplicationScalarExtensionBenchmarks
{
    /// <summary>Reusable rooted typed callback.</summary>
    private readonly ApplicationScalarFunction _function = ApplicationScalarFunction.Create<int, int>("app_twice", static value => value + value);

    /// <summary>Database with explicitly activated application exports.</summary>
    private Database _database = null!;

    /// <summary>Registers and activates outside measured SQL dispatch.</summary>
    /// <returns>Activation completion.</returns>
    [GlobalSetup]
    public async Task Setup()
    {
        _database = new([new("business", "1.0.0", [_function])]);
        _ = await _database.ExecuteSqlAsync("LOAD business", CancellationToken.None).ConfigureAwait(false);
    }

    /// <summary>Materializes a scalar result through the typed adapter.</summary>
    /// <returns>Boxed SQL result.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object? Invoke() => _function.Binding.Invoke([1], CancellationToken.None);

    /// <summary>Binds SQL and materializes its scalar row.</summary>
    /// <returns>The application scalar result.</returns>
    [Benchmark]
    public async Task<object?> Sql()
    {
        var row = await _database.Current.QuerySql("SELECT app_twice(1) AS value", CancellationToken.None).SingleAsync().ConfigureAwait(false);
        return row["value"];
    }
}
