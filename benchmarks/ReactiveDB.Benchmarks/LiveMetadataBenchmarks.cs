// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Compares foreign-key metadata query construction across four live adapters without connection overhead.</summary>
[MemoryDiagnoser]
[System.Diagnostics.DebuggerDisplay("Live foreign-key query construction")]
public class LiveMetadataBenchmarks
{
    /// <summary>Target table.</summary>
    private const string TableName = "telemetry";

    /// <summary>Database whose connection factory must remain unused during construction.</summary>
    private RelationalDatabase _database = null!;

    /// <summary>Prepares a factory that rejects unexpected eager connection access.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _database = new(static () => throw new InvalidOperationException("Metadata construction must not open a connection."));
        _ = Sqlite();
        _ = PostgreSql();
        _ = MySql();
        _ = SqlServer();
    }

    /// <summary>Constructs the deferred SQLite foreign-key query.</summary>
    /// <returns>Unenumerated metadata query.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Sqlite() =>
        SqliteLive.ForeignKeysAsync(_database, TableName, "main", CancellationToken.None);

    /// <summary>Constructs the deferred PostgreSQL foreign-key query.</summary>
    /// <returns>Unenumerated metadata query.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> PostgreSql() =>
        PostgreSqlLive.ForeignKeysAsync(_database, TableName, "public", CancellationToken.None);

    /// <summary>Constructs the deferred MySQL foreign-key query.</summary>
    /// <returns>Unenumerated metadata query.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> MySql() =>
        MySqlLive.ForeignKeysAsync(_database, TableName, "sensors", CancellationToken.None);

    /// <summary>Constructs the deferred SQL Server foreign-key query.</summary>
    /// <returns>Unenumerated metadata query.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> SqlServer() =>
        SqlServerLive.ForeignKeysAsync(_database, TableName, "dbo", CancellationToken.None);
}
