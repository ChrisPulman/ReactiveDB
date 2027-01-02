// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Upgrades catalogs with schemas, macros, views, sequences, constraints and wide types from released packages.</summary>
/// <param name="version">Published package version.</param>
[Arguments("0.1.0-alpha.1")]
[Arguments("0.1.0-alpha.2")]
public sealed class ReleasedCatalogFixtureTests(string version)
{
    /// <summary>Version recovered after replaying the released segment.</summary>
    private const long ReplayedVersion = 12L;

    /// <summary>Paged checkpoint selector.</summary>
    private const int Paged = 2;

    /// <summary>First value that the released package drew from its sequence.</summary>
    private const int FirstSequenceValue = 10;

    /// <summary>Checks each released definition and value before and after every checkpoint format.</summary>
    /// <param name="format">Checkpoint format, from the default JSON container to generation 3.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [MatrixDataSource]
    public async Task CatalogSurvivesUpgrade([Matrix(1, 2, 3)] int format)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "catalog.dbrx");
            var segment = Path.Combine($"{path}.wal", "00000000000000000012.wal");
            _ = Directory.CreateDirectory($"{path}.wal");
            File.Copy(LegacyFixtureTests.Fixture($"{version}-catalog.dbrx"), path);
            File.Copy(LegacyFixtureTests.Fixture($"{version}-catalog.wal"), segment);
            var checkpoint = await File.ReadAllBytesAsync(path);
            var journal = await File.ReadAllBytesAsync(segment);
            await using (var released = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(released.Current.Version).IsEqualTo(ReplayedVersion);
                await AssertCatalogAsync(released, FirstSequenceValue);
                await Assert.That(await File.ReadAllBytesAsync(path)).IsEquivalentTo(checkpoint);
                await Assert.That(await File.ReadAllBytesAsync(segment)).IsEquivalentTo(journal);
                _ = await released.ExecuteSqlAsync("INSERT INTO items SELECT nextval('q'), 'upgraded'", CancellationToken.None);
                await PublishAsync(released, format);
            }

            await using var upgraded = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(upgraded.Current.Version).IsEqualTo(ReplayedVersion + 1);
            await AssertCatalogAsync(upgraded, FirstSequenceValue + 1);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the released definitions, their enforcement and the exact stored values.</summary>
    /// <param name="database">Recovered database.</param>
    /// <param name="lastKey">Largest key drawn from the sequence.</param>
    /// <returns>Verification completion.</returns>
    private static async Task AssertCatalogAsync(DatabaseFile database, int lastKey)
    {
        const decimal amount = 1234567890.123456789012345678M;
        const double tenth = 0.1;
        const int doubled = 8;
        const string wide = """
            SELECT h, u, d, f, t, da, b::VARCHAR AS b, l::VARCHAR AS l, g, iv = INTERVAL '1 month 2 days' AS iv, tz, j::VARCHAR AS j, bo
            FROM types WHERE i = 9223372036854775807
            """;
        var values = await database.Current.QuerySql(wide, CancellationToken.None).SingleAsync();
        await Assert.That(values["h"]).IsEqualTo(Int128.MaxValue);
        await Assert.That(values["u"]).IsEqualTo(ulong.MaxValue);
        await Assert.That(values["d"]).IsEqualTo(amount);
        await Assert.That(values["f"]).IsEqualTo(tenth);
        await Assert.That(values["t"]).IsEqualTo(DateTime.Parse("2024-02-29T23:59:59.123456", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(values["da"]).IsEqualTo(DateOnly.MinValue);
        await Assert.That(values["b"]).IsEqualTo("""\x00\xFF""");
        await Assert.That(values["l"]).IsEqualTo("[1, NULL, 3]");
        await Assert.That(values["g"]).IsEqualTo(Guid.Parse("00112233-4455-6677-8899-aabbccddeeff"));
        await Assert.That((bool)values["iv"]!).IsTrue();
        await Assert.That(values["tz"]).IsEqualTo(DateTimeOffset.Parse("2024-03-31T01:30:00Z", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(values["j"]).IsEqualTo("""{"a":9007199254740993}""");
        await Assert.That((bool)values["bo"]!).IsTrue();
        var nulls = await database.Current.QuerySql("SELECT count(*) AS n FROM types WHERE i = 1 AND coalesce(h::VARCHAR, d::VARCHAR, j::VARCHAR) IS NULL", CancellationToken.None).SingleAsync();
        await Assert.That(nulls["n"]).IsEqualTo(1L);
        var view = await database.Current.QuerySql("SELECT max(id) AS id, twice(4) AS doubled FROM v", CancellationToken.None).SingleAsync();
        await Assert.That(view["id"]).IsEqualTo(lastKey);
        await Assert.That(view["doubled"]).IsEqualTo(doubled);

        foreach (var (statement, message) in new[]
        {
            ("INSERT INTO items VALUES (50, 'journal')", "Duplicate value for UNIQUE (name)."),
            ("INSERT INTO child VALUES (1, 99)", "Foreign key in 'child' has no matching row in 'items'."),
            ("INSERT INTO child VALUES (0, 1)", "Row violates a CHECK constraint."),
            ("CREATE SCHEMA s", "Schema 's' already exists."),
        })
        {
            await Assert.That(async () => await database.ExecuteSqlAsync(statement, CancellationToken.None)).Throws<InvalidOperationException>().WithMessage(message);
        }
    }

    /// <summary>Publishes the selected checkpoint format.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="format">Checkpoint format.</param>
    /// <returns>Publication completion.</returns>
    private static ValueTask PublishAsync(DatabaseFile database, int format) => format switch
    {
        1 => database.CheckpointAsync(CancellationToken.None),
        Paged => database.CheckpointPagedAsync(CancellationToken.None),
        _ => database.CheckpointFormat3Async(CancellationToken.None),
    };
}
