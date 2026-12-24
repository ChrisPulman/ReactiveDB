// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsupported SQLite indexes do not impose plain destination uniqueness.</summary>
public sealed class SqliteSkippedIndexTests
{
    /// <summary>Automatic constraints and supported case indexes reject duplicates while excluded rows and unsupported indexes allow them.</summary>
    /// <param name="table">Selected source table.</param>
    /// <param name="index">Source index name.</param>
    /// <param name="marker">Expected index SQL fragment, or null for an automatic index.</param>
    /// <param name="insert">Destination insertion that duplicates an indexed value.</param>
    /// <param name="count">Expected row count after insertion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("partials", "idx_partial", "WHERE", "INSERT INTO partials VALUES ('same', 0)", 4)]
    [Arguments("expressions", "idx_expression", "lower(value)", "INSERT INTO expressions VALUES ('ONE')", 2)]
    [Arguments("collations", "idx_collation", "COLLATE NOCASE", "INSERT INTO collations VALUES ('one')", 3)]
    [Arguments("automatic", "sqlite_autoindex_automatic_1", null, "INSERT INTO automatic VALUES ('one')", 2)]
    public async Task CheckDuplicatePolicyAsync(string table, string index, string? marker, string insert, int count)
    {
        await using var data = new MemoryStream(Fixture());
        await using var source = await SqliteSnapshot.OpenAsync(data, true, CancellationToken.None);
        SqliteSchemaEntry? found = null;
        await foreach (var entry in source.ReadSchemaAsync(CancellationToken.None))
        {
            if (entry.Name == index)
            {
                found = entry;
            }
        }

        await Assert.That(found).IsNotNull();
        await Assert.That(found!.Type).IsEqualTo("index");
        await Assert.That(found.TableName).IsEqualTo(table);
        if (marker is null)
        {
            await Assert.That(found.Sql).IsNull();
        }
        else
        {
            await Assert.That(found.Sql).IsNotNull();
            await Assert.That(found.Sql!.Contains(marker, StringComparison.OrdinalIgnoreCase)).IsTrue();
        }

        var destination = new Database();
        _ = await SqliteMigration.ImportTablesAsync(destination, source, [table], 1, CancellationToken.None);
        if (marker is null || table == "expressions")
        {
            await Assert.That(async () => await destination.ExecuteSqlAsync(insert, CancellationToken.None)).Throws<InvalidOperationException>();
        }
        else
        {
            _ = await destination.ExecuteSqlAsync(insert, CancellationToken.None);
        }

        var rows = await destination.Current.QuerySql($"SELECT value FROM {table}", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
    }

    /// <summary>Returns a SQLite-generated fixture with partial, expression, NOCASE and automatic unique indexes.</summary>
    /// <returns>Independent SQLite database bytes.</returns>
    /// <remarks>The partial index excludes two rows sharing a value; the other three tables contain distinct values.</remarks>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Fixture() => SqliteExpressionFixture.Data();
}
