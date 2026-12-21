// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks indexes imported with a selected SQLite table.</summary>
public sealed class SqliteImportedIndexTests
{
    /// <summary>Indexed lookup over repeated values.</summary>
    private const string LookupQuery = "SELECT id FROM items WHERE category = 'same' ORDER BY id";

    /// <summary>Composite unique lookup.</summary>
    private const string UniqueQuery = "SELECT id FROM items WHERE region = 'north' AND code = 2";

    /// <summary>Imports explicit indexes for the selected table and excludes indexes on other tables.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SelectedIndexesSupportLookupsAndEnforceUniqueness()
    {
        await using var stream = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var database = new Database();
        const int batchSize = 2;
        var result = await SqliteMigration.ImportTablesAsync(database, source, ["items"], batchSize, CancellationToken.None);
        const long expectedRows = 3;
        await Assert.That(result.Rows).IsEqualTo(expectedRows);
        await Assert.That(string.Join(",", database.Current.Names)).IsEqualTo("items");
        await Assert.That(await ReadAsync(database.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ix_category'")).IsEqualTo("ix_category");
        await Assert.That(await ReadAsync(database.Current, "SELECT index_name FROM reactivedb_indexes() WHERE index_name = 'ux_region_code'")).IsEqualTo("ux_region_code");
        await Assert.That(await ReadAsync(database.Current, "SELECT is_unique FROM reactivedb_indexes() WHERE index_name = 'ix_category'")).IsEqualTo("False");
        await Assert.That(await ReadAsync(database.Current, "SELECT is_unique FROM reactivedb_indexes() WHERE index_name = 'ux_region_code'")).IsEqualTo("True");
        await Assert.That(await ReadAsync(database.Current, "SELECT COUNT(*) FROM reactivedb_indexes() WHERE index_name = 'ix_skipped'")).IsEqualTo("0");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {LookupQuery}", "scan")).IsEqualTo("lookup index");
        await Assert.That(await SqlVectorizedFixture.PlanAsync(database, $"EXPLAIN {UniqueQuery}", "scan")).IsEqualTo("unique index");
        await Assert.That(await ReadAsync(database.Current, LookupQuery)).IsEqualTo("1,2");
        await Assert.That(await ReadAsync(database.Current, UniqueQuery)).IsEqualTo("2");

        var before = database.Current.Version;
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO items VALUES (4,'new','north',2)", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(database.Current.Version).IsEqualTo(before);
        _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (4,'same','west',2)", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, LookupQuery)).IsEqualTo("1,2,4");
        await Assert.That(async () => await database.ExecuteSqlAsync("UPDATE items SET region = 'north' WHERE id = 4", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await ReadAsync(database.Current, UniqueQuery)).IsEqualTo("2");
    }

    /// <summary>Returns an independent snapshot containing indexed items and an indexed unselected table.</summary>
    /// <returns>Stream containing the portable snapshot.</returns>
    /// <remarks>The items table contains three rows, a nonunique category index and a unique (region, code) index.
    /// The skipped table and its index exist to check selection boundaries.</remarks>
    internal static MemoryStream Fixture()
    {
        const string encoded =
            "G/8NAMT/GkvfWzhAdfMT3jB53DAoQGordFn6ToQ9Veapm95gjhIP/EcbdGM4N2ngxcu6MMok5wQTzDHM3NqMHj4ixNaxmgy5XrNT46MDG8crbnXvcGfh2DVBgUSrcwCCgiuHBWDAkpgNovbxCwsACrreX/EcZXzKBCU7mw90+lr/0dbG/v7KcnfDdoz5tgnvJtraB7y7f7x8Y9n1Dk34bj/mRsZ6B9vGZl2/n612C3fF+1DFtA5IhfDmf/p3Ts7nDlfWNvZ255b2llcWc6oa+9dMDvWOTnrXO9TpZxzWdsNDDq+UGyCq0xXdKiBFwiXj2sb53DCDSmtosoqonFg7UbHFoIjwQYv3AAA6qrIDPYcv0engH+GZ8DMT1c5RpABu4CH5y4sD0LwDvzDNOzThpLYQCa8eFudBWEsqi5TwaGFnJXFASSVokZKwUo7EwBvyJfiSf/gZmx3WwriwdUinAsJWQZ0KBBgDr8U0+IvvmBYnYiTM2cCjo0bIicClwkbC4euv1DgA8h/4D43bUIPBSAw8qv/B/+KG0QwH4+TeNQo+ZB8/Z3K00GUDUpDNOSrcgFADPJbnwgiiu+EhLg84+x1S8Q0A";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(input, CompressionMode.Decompress);
        var output = new MemoryStream();
        compressed.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
