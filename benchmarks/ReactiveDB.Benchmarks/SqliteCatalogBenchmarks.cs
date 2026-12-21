// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures catalog-driven SQLite migration with different batch sizes.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("SQLite catalog import, batch = {BatchRows}")]
public class SqliteCatalogBenchmarks
{
    /// <summary>Number of event rows in the fixture.</summary>
    private const long ExpectedRows = 600;

    /// <summary>Sum of the fixture's sensor identifiers.</summary>
    private const long ExpectedSensorTotal = 1500;

    /// <summary>SQLite-generated snapshot bytes prepared outside the measurement.</summary>
    private readonly byte[] _bytes = Tests.SqliteIndexFixtures.Large();

    /// <summary>Gets or sets the maximum rows per migration batch.</summary>
    [Params(16, 256)]
    public int BatchRows { get; set; }

    /// <summary>Validates migration statistics and destination values.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The imported fixture differs.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var database = new Database();
        var result = await ImportAsync(database);
        var row = await database.Current.QuerySql("SELECT COUNT(*) AS samples, SUM(sensor) AS sensors FROM events", CancellationToken.None).SingleAsync();
        if (result.Rows != ExpectedRows || result.Batches != (ExpectedRows + BatchRows - 1) / BatchRows || !result.Atomic
            || Convert.ToInt64(row["samples"], CultureInfo.InvariantCulture) != ExpectedRows
            || Convert.ToInt64(row["sensors"], CultureInfo.InvariantCulture) != ExpectedSensorTotal)
        {
            throw new InvalidOperationException("SQLite catalog import differs from the fixture.");
        }
    }

    /// <summary>Imports every user table into a fresh database.</summary>
    /// <returns>Committed migration statistics.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task<SqliteMigrationResult> Import() => ImportAsync(new());

    /// <summary>Opens a fresh source snapshot and imports its user tables.</summary>
    /// <param name="database">Fresh destination database.</param>
    /// <returns>Committed migration statistics.</returns>
    private async Task<SqliteMigrationResult> ImportAsync(Database database)
    {
        await using var stream = new MemoryStream(_bytes, false);
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        return await SqliteMigration.ImportTablesAsync(database, source, [], BatchRows, CancellationToken.None);
    }
}
