// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks that unsupported SQLite keys and foreign-key actions are omitted during import.</summary>
public sealed class SqliteImportSkippedKeyTests
{
    /// <summary>Rows in the source fixture.</summary>
    private const long SourceRows = 2;

    /// <summary>Unsupported collation, conflict policy and cascading foreign key do not impose partial constraints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsupportedConstraintsAreOmitted()
    {
        var token = CancellationToken.None;
        await using var stream = Fixture();
        await using var source = await SqliteSnapshot.OpenAsync(stream, true, token);
        var database = new Database();
        var result = await SqliteMigration.ImportTablesAsync(database, source, [], 1, token);
        await Assert.That(result.Rows).IsEqualTo(SourceRows);
        await Assert.That(result.Atomic).IsTrue();

        // The original NOCASE unique key would reject both case variants and exact duplicates.
        _ = await database.ExecuteSqlAsync("INSERT INTO child VALUES (2,'alpha','second',1)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO child VALUES (3,'Alpha','third',1)", token);
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM child WHERE label = 'Alpha'")).IsEqualTo("2");
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM child WHERE label = 'alpha'")).IsEqualTo("1");

        // The original REPLACE policy would delete the existing row with the same code.
        _ = await database.ExecuteSqlAsync("INSERT INTO child VALUES (4,'other','same',1)", token);
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM child WHERE code = 'same'")).IsEqualTo("2");
        await Assert.That(await ReadAsync(database.Current, "SELECT label FROM child WHERE id = 1")).IsEqualTo("Alpha");

        // The original cascading reference would reject an orphan and delete existing children.
        _ = await database.ExecuteSqlAsync("INSERT INTO child VALUES (5,'orphan','fifth',999)", token);
        _ = await database.ExecuteSqlAsync("DELETE FROM parent WHERE id = 1", token);
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM child WHERE parent_id = 1")).IsEqualTo("4");
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM child WHERE parent_id = 999")).IsEqualTo("1");
        await Assert.That(async () => await database.ExecuteSqlAsync("INSERT INTO child VALUES (1,'pk','pk',999)", token))
            .Throws<InvalidOperationException>();
    }

    /// <summary>Creates a standalone SQLite snapshot with deliberately unsupported constraints.</summary>
    /// <returns>A fresh decompressed fixture stream.</returns>
    /// <remarks>Generated offline using SQLite: parent(id INTEGER PRIMARY KEY); child(id INTEGER PRIMARY KEY,
    /// label TEXT, code TEXT, parent_id INTEGER, UNIQUE(label COLLATE NOCASE), UNIQUE(code) ON CONFLICT REPLACE,
    /// FOREIGN KEY(parent_id) REFERENCES parent(id) ON DELETE CASCADE). The fixture contains parent (1) and
    /// child (1, 'Alpha', 'same', 1).</remarks>
    private static MemoryStream Fixture()
    {
        const string encoded = "G/8JAB6HsTP6RtZ0EWS5+Imgmm7vacUlAYdQOGSptgtZhEYzWIk1uG5522CS0D/+RYT40U+RpM+ikYKuWKtkZtSl3wrIg+GVvW89tVIslIl2C0icwhyyG6YXPPMKPB33up//gf7NJokwGxDKqAAgoQyAIH5QNuwOyq7i4Ro/LriZUlEUcR+dF7+NvMp9HAbz2Mrksxe8z7nsM/S28qyvl2kolqxZ7IrEJG73i21JEEpKIjbaylb1MO3Yepu4whpsN0fQdhP/qqKg9IkYNmaHrvgQL4geTtQOs70gr2iOZT4HZPoaKFeLcRGe3uc9gZ9I7bXh8zK70M7q6JcRpdX9EgSJXb8fp7uIc8DYu7uPmH9LdYmMiL+BXGX7FMk7UD8hCQrPu1FR0NAwy+z81+sXKEEh4F69VLwHQM0bkqdsWytljX8A";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var compressed = new BrotliStream(input, CompressionMode.Decompress);
        var output = new MemoryStream();
        compressed.CopyTo(output);
        output.Position = 0;
        return output;
    }
}
