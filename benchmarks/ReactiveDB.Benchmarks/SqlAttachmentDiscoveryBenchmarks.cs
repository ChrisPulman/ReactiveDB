// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures discovery across a connection's attached catalogs.</summary>
[MemoryDiagnoser]
[DebuggerDisplay("Attachments = {AttachmentCount}")]
public class SqlAttachmentDiscoveryBenchmarks : IAsyncDisposable
{
    /// <summary>Common table definition in each catalog.</summary>
    private const string CreateTable = "CREATE TABLE telemetry (id INTEGER, reading DOUBLE)";

    /// <summary>Number of columns in each table.</summary>
    private const int ColumnCount = 2;

    /// <summary>Connection containing the fixture catalogs.</summary>
    private DatabaseConnection _connection = null!;

    /// <summary>Gets or sets the number of attached catalogs.</summary>
    [Params(1, 8)]
    public int AttachmentCount { get; set; }

    /// <summary>Creates the catalogs and verifies both discovery commands.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="InvalidOperationException">The discovered catalogs or tables differ from the fixture.</exception>
    [GlobalSetup]
    public async Task SetupAsync()
    {
        var primary = new Database();
        _ = await primary.ExecuteSqlAsync(CreateTable, CancellationToken.None);
        _connection = new(primary);
        for (var index = 0; index < AttachmentCount; index++)
        {
            var attached = new Database();
            _ = await attached.ExecuteSqlAsync(CreateTable, CancellationToken.None);
            await _connection.AttachAsync(Alias(index), attached, true, CancellationToken.None);
        }

        VerifyDatabases(await DatabasesAsync(), AttachmentCount);
        VerifyTables(await AllTablesAsync(), AttachmentCount);
    }

    /// <summary>Lists the primary and attached database names.</summary>
    /// <returns>Materialized catalog rows.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> DatabasesAsync() =>
        _connection.QuerySql("SHOW DATABASES", CancellationToken.None).ToArrayAsync();

    /// <summary>Lists table metadata across the connection's catalogs.</summary>
    /// <returns>Materialized table metadata.</returns>
    [Benchmark]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<IReadOnlyDictionary<string, object?>[]> AllTablesAsync() =>
        _connection.QuerySql("SHOW ALL TABLES", CancellationToken.None).ToArrayAsync();

    /// <summary>Releases the connection after measurement.</summary>
    /// <returns>Cleanup completion.</returns>
    [GlobalCleanup]
    public async ValueTask DisposeAsync()
    {
        await _connection.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }

    /// <summary>Builds the expected catalog name set.</summary>
    /// <param name="count">Number of attached catalogs.</param>
    /// <returns>Primary and attached names.</returns>
    private static HashSet<string> Catalogs(int count)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "reactivedb" };
        for (var index = 0; index < count; index++)
        {
            _ = names.Add(Alias(index));
        }

        return names;
    }

    /// <summary>Forms an attachment alias.</summary>
    /// <param name="index">Attachment number.</param>
    /// <returns>Catalog name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static string Alias(int index) => string.Create(CultureInfo.InvariantCulture, $"site{index}");

    /// <summary>Checks that every expected catalog appears once.</summary>
    /// <param name="rows">Database discovery rows.</param>
    /// <param name="count">Number of attachments.</param>
    /// <exception cref="InvalidOperationException">A catalog is missing or duplicated.</exception>
    private static void VerifyDatabases(IReadOnlyDictionary<string, object?>[] rows, int count)
    {
        var names = Catalogs(count);
        foreach (var row in rows)
        {
            if (row["database_name"] is not string name || !names.Remove(name))
            {
                throw new InvalidOperationException("Unexpected discovered database.");
            }
        }

        if (names.Count != 0)
        {
            throw new InvalidOperationException("Missing discovered database.");
        }
    }

    /// <summary>Checks table metadata for each expected catalog.</summary>
    /// <param name="rows">Table discovery rows.</param>
    /// <param name="count">Number of attachments.</param>
    /// <exception cref="InvalidOperationException">A table or its metadata differs.</exception>
    private static void VerifyTables(IReadOnlyDictionary<string, object?>[] rows, int count)
    {
        var names = Catalogs(count);
        foreach (var row in rows)
        {
            if (row["database"] is not string database || !names.Remove(database) || !HasExpectedTable(row))
            {
                throw new InvalidOperationException("Unexpected discovered table metadata.");
            }
        }

        if (names.Count != 0)
        {
            throw new InvalidOperationException("Missing discovered table.");
        }
    }

    /// <summary>Checks the table identity and its columns.</summary>
    /// <param name="row">Table metadata.</param>
    /// <returns>Whether the table matches the fixture.</returns>
    private static bool HasExpectedTable(IReadOnlyDictionary<string, object?> row) =>
        Equals(row["schema"], "main") && Equals(row["name"], "telemetry") && Equals(row["temporary"], false)
        && row["column_names"] is IReadOnlyList<string> columns && columns.Count == ColumnCount
        && Equals(columns[0], "id") && Equals(columns[1], "reading");
}
