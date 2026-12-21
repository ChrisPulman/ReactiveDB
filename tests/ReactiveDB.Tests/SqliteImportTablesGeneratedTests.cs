// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies materialized generated and evolved fields in SQL table imports.</summary>
public sealed class SqliteImportTablesGeneratedTests
{
    /// <summary>Number of imported rows from the generated fixture.</summary>
    private const long GeneratedRows = 4;

    /// <summary>Number of rows imported from the evolved fixture.</summary>
    private const long EvolvedRows = 2;

    /// <summary>First virtual generated integer.</summary>
    private const long Doubled = 20;

    /// <summary>First dependent generated integer.</summary>
    private const long Total = 21;

    /// <summary>First generated index total.</summary>
    private const long IndexTotal = 7;

    /// <summary>First generated index value.</summary>
    private const long IndexTwice = 6;

    /// <summary>Virtual generated column.</summary>
    private const string DoubledColumn = "doubled";

    /// <summary>Stored generated column.</summary>
    private const string StampColumn = "stamp";

    /// <summary>Dependent generated column.</summary>
    private const string TotalColumn = "total";

    /// <summary>Replacement value proving the imported generated column is ordinary.</summary>
    private const long Replacement = 777;

    /// <summary>Image with one record predating an added defaulted column.</summary>
    private const string EvolvedFixture =
        "U1FMaXRlIGZvcm1hdCAzAAIAAQEAQCAgAAAABAAAAAIAAAAAAAAAAAAAAAIAAAAEAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAEAC6VzA0AAAABAXYAAXYAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAACB"
        + "BwEHFyUlAYFRdGFibGVtZWFzdXJlbWVudHNtZWFzdXJlbWVudHMCQ1JFQVRFIFRBQkxFIG1lYXN1cmVtZW50cyhpZCBJTlRFR0VS"
        + "IFBSSU1BUlkgS0VZLCB0ZW1wIFJFQUwsIG5vdGUgVEVYVCwgc2Vuc29yIFRFWFQgREVGQVVMVCAnb2xkJykNAAAAAgHnAAH5AecA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"
        + "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAECsFAAcTAEACAAAAAAAAbm93BSoEAAEAAw==";

    /// <summary>Source names for the generated fixture.</summary>
    private static readonly string[] GeneratedTables = ["readings", "events"];

    /// <summary>Source name for the evolved fixture.</summary>
    private static readonly string[] EvolvedTables = ["measurements"];

    /// <summary>Copies both generated kinds as writable values in ordinary SQL columns.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedValuesAreMaterializedAsOrdinaryColumns()
    {
        await using var stream = new MemoryStream(SqliteGeneratedFixtures.Small());
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, GeneratedTables, 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(GeneratedRows);
        var rows = await destination.Current.QuerySql("SELECT id, raw, doubled, stamp, total FROM readings ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0][DoubledColumn]).IsEqualTo(Doubled);
        await Assert.That(rows[0][StampColumn]).IsEqualTo("AB:1");
        await Assert.That(rows[0][TotalColumn]).IsEqualTo(Total);
        await Assert.That(rows[1][DoubledColumn]).IsNull();
        await Assert.That(rows[1][StampColumn]).IsEqualTo("XY:2");
        await Assert.That(rows[1][TotalColumn]).IsNull();
        var indexed = await destination.Current.QuerySql("SELECT value, twice, total FROM events ORDER BY sensor, tick", CancellationToken.None).ToArrayAsync();
        await Assert.That(indexed[0]["twice"]).IsEqualTo(IndexTwice);
        await Assert.That(indexed[0][TotalColumn]).IsEqualTo(IndexTotal);

        await destination.ExecuteSqlAsync("UPDATE readings SET doubled = 777, stamp = 'manual' WHERE id = 1", CancellationToken.None);
        var changed = await destination.Current.QuerySql("SELECT raw, doubled, stamp, total FROM readings WHERE id = 1", CancellationToken.None).SingleAsync();
        await Assert.That(changed[DoubledColumn]).IsEqualTo(Replacement);
        await Assert.That(changed[StampColumn]).IsEqualTo("manual");
        await Assert.That(changed[TotalColumn]).IsEqualTo(Total);
    }

    /// <summary>Restores a trailing default for an old record without replacing explicit nulls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EvolvedSourceDefaultsAreMaterialized()
    {
        await using var stream = new MemoryStream(Convert.FromBase64String(EvolvedFixture));
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, CancellationToken.None);
        var destination = new Database();
        var result = await SqliteMigration.ImportTablesAsync(destination, source, EvolvedTables, 1, CancellationToken.None);
        await Assert.That(result.Rows).IsEqualTo(EvolvedRows);
        var rows = await destination.Current.QuerySql("SELECT id, sensor FROM measurements ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows[0]["sensor"]).IsEqualTo("old");
        await Assert.That(rows[1]["sensor"]).IsNull();
    }
}
