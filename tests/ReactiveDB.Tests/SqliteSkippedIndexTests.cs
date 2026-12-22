// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Checks unsupported SQLite indexes do not impose plain destination uniqueness.</summary>
public sealed class SqliteSkippedIndexTests
{
    /// <summary>Only a supported table declaration enforces uniqueness when index SQL is missing or unsupported.</summary>
    /// <param name="table">Selected source table.</param>
    /// <param name="index">Source index name.</param>
    /// <param name="marker">Expected index SQL fragment, or null for an automatic index.</param>
    /// <param name="insert">Destination insertion that duplicates an indexed value.</param>
    /// <param name="count">Expected row count after insertion.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("partials", "idx_partial", "WHERE", "INSERT INTO partials VALUES ('same', 0)", 4)]
    [Arguments("expressions", "idx_expression", "lower(value)", "INSERT INTO expressions VALUES ('one')", 3)]
    [Arguments("collations", "idx_collation", "COLLATE NOCASE", "INSERT INTO collations VALUES ('one')", 3)]
    [Arguments("automatic", "sqlite_autoindex_automatic_1", null, "INSERT INTO automatic VALUES ('one')", 2)]
    public async Task OnlyDeclaredUniqueConstraintRejectsDuplicate(string table, string index, string? marker, string insert, int count)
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
        if (marker is null)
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
    internal static byte[] Fixture()
    {
        const string encoded =
            "G/8VAMTnW0v/n9nldyowwXaKrBOehHcDpLpvwhs6mjS1MaKq8oSsrLBnXHwJJ24JQokH/r3UrwUYvQ/wjwWWB9g2m8HL+9HCEQY4"
            + "x9FuOHNrwz4REuJonhJ6rpe51eryQun29H61cWqdfgUBEqNaA0gFPUFCAB4AEk87xdN3bR8A+R8AYv5HC+8hauAHtQ/teaF6cIuX"
            + "6Rb4W+Xu2+JteLQbafoTK2Zszej1bHZ53ejZbNJs6RJtnWe6VOb+5vi5+z/2uuODB1MyULducX25XK+lV2W8avprY+MLBg3C2Umv"
            + "ma21B4UI1a3BJhtrtuFKe5LlmxIpuLGIra7zTBdDwCc+0JszZsXo/RN7MPRinoEaHOTxgRqj+bxoZgAUdFOPr78d9Wy2BiD0KgAk"
            + "r8Df/MQrJGvGUvbGdseVb/ZCIbuipj3dC6lQyfhcSH+CPxG0RPayU3wGlRUAgt/Av/zWB8Z9ITrcRdWn6KieccDbp+BX8C+/yi/d"
            + "UHbQXVRFIDvi6tmeUBXH/rRb4AeuMEELr5Ek4Z+bJvxA3bjBVb8aXeuo48rqWVPLB9Fj5XVaXxIPvgGWXTNtVh7MAd9szsBDG/zI"
            + "JbTZJabpMFDXr7NgHLc9d9VT68odJZ9E7JF3fCD8YX7wIgqUuU6QzlizflK6vcKeuyoJcQWoWLzA3yQFEAFAGYTq3g1eqpKwMGLD"
            + "FL4ZMV8wXWH2BTrPGPHcT+QLC2NrRmf5xNiqeUCws64PMOvOAQ==";
        using var input = new MemoryStream(Convert.FromBase64String(encoded));
        using var decompressor = new BrotliStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        decompressor.CopyTo(output);
        return output.ToArray();
    }
}
