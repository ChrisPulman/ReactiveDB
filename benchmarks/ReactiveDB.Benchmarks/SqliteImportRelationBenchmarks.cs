// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures SQLite relational import at small and large batch sizes.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQLite relational import, batch = {BatchRows}")]
public class SqliteImportRelationBenchmarks
{
    /// <summary>Number of imported parent and child rows.</summary>
    private const long ExpectedRows = 5;

    /// <summary>Number of parent rows.</summary>
    private const long ParentRows = 2;

    /// <summary>Number of child rows.</summary>
    private const long ChildRows = 3;

    /// <summary>Number of children with matching parent keys.</summary>
    private const long MatchedRows = 2;

    /// <summary>Number of populated tables.</summary>
    private const long TableCount = 2;

    /// <summary>SQLite snapshot prepared outside the measured operation.</summary>
    private static readonly byte[] Bytes = ReadFixture();

    /// <summary>Gets or sets the maximum number of rows per batch.</summary>
    [Params(1, 256)]
    public int BatchRows { get; set; }

    /// <summary>Validates the imported fixture and migration statistics.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The result differs from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var database = new Database();
        var result = await ImportAsync(database, BatchRows);
        var batches = BatchRows == 1 ? ExpectedRows : TableCount;
        if (result.Rows != ExpectedRows || result.Batches != batches || !result.Atomic)
        {
            throw new InvalidOperationException("Unexpected SQLite relational import statistics.");
        }

        await CheckCountAsync(database.Current, "SELECT COUNT(*) AS n FROM parents", ParentRows);
        await CheckCountAsync(database.Current, "SELECT COUNT(*) AS n FROM children", ChildRows);
        await CheckCountAsync(database.Current, "SELECT COUNT(*) AS n FROM children c JOIN parents p ON c.parent_id = p.id", MatchedRows);
    }

    /// <summary>Imports all fixture tables into a fresh database.</summary>
    /// <returns>Committed migration statistics.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> ImportAsync() => ImportAsync(new(), BatchRows);

    /// <summary>Reads the reusable fixture bytes.</summary>
    /// <returns>SQLite snapshot bytes.</returns>
    private static byte[] ReadFixture()
    {
        using var stream = Tests.SqliteRelationalFixture.Open();
        return stream.ToArray();
    }

    /// <summary>Imports every source table into a new destination.</summary>
    /// <param name="database">Destination database.</param>
    /// <param name="batchRows">Maximum rows per batch.</param>
    /// <returns>Committed migration statistics.</returns>
    private static async Task<SqliteMigrationResult> ImportAsync(Database database, int batchRows)
    {
        await using var stream = new MemoryStream(Bytes, false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await SqliteMigration.ImportTablesAsync(database, source, [], batchRows, CancellationToken.None);
    }

    /// <summary>Checks a scalar row count.</summary>
    /// <param name="snapshot">Imported database snapshot.</param>
    /// <param name="sql">Count query.</param>
    /// <param name="expected">Expected count.</param>
    /// <returns>Validation completion.</returns>
    /// <exception cref="InvalidOperationException">The count differs.</exception>
    private static async Task CheckCountAsync(DatabaseSnapshot snapshot, string sql, long expected)
    {
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        if (row["n"] is not { } count || Convert.ToInt64(count, CultureInfo.InvariantCulture) != expected)
        {
            throw new InvalidOperationException("Unexpected SQLite relational import count.");
        }
    }
}
