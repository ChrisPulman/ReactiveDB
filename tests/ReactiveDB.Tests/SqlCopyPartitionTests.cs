// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks partitioned COPY output through the public file readers.</summary>
public sealed class SqlCopyPartitionTests
{
    /// <summary>Number of payload columns and rows per batch.</summary>
    private const int Two = 2;

    /// <summary>Partition values retain their identity and do not become physical file columns.</summary>
    /// <param name="format">COPY format.</param>
    /// <param name="extension">Output extension.</param>
    /// <param name="reader">File reader.</param>
    /// <param name="options">Reader-specific options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CSV", "csv", "read_csv", ", header=true")]
    [Arguments("JSON", "json", "read_ndjson", "")]
    [Arguments("PARQUET", "parquet", "read_parquet", "")]
    public async Task RoundTripsUnsafeAndDistinctValues(string format, string extension, string reader, string options)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, payload VARCHAR, k VARCHAR)");
        _ = await root.ExecuteAsync(
            """
            INSERT INTO src VALUES
            (1,'value',NULL), (2,'value',''), (3,'value','__HIVE_DEFAULT_PARTITION__'),
            (4,'value','a/b'), (5,'value','a\b'), (6,'value','C:'),
            (7,'value','.'), (8,'value','..'), (9,'value','CON'), (10,'value','NUL.txt'),
            (11,'value','Alpha'), (12,'value','alpha'), (13,'value',chr(38634) || chr(9731)),
            (14,'value','a%2Fb'), (15,'value','end.'), (16,'value','end ')
            """);
        string?[] expected = [null, string.Empty, "__HIVE_DEFAULT_PARTITION__", "a/b", "a\\b", "C:", ".", "..", "CON", "NUL.txt", "Alpha", "alpha", "\u96ea\u2603", "a%2Fb", "end.", "end "];

        await Assert.That(await root.ExecuteAsync($"COPY src TO 'parts' (FORMAT {format}, PARTITION_BY (k))")).IsEqualTo((long)expected.Length);
        var rows = await root.Database.QueryFilesSqlAsync($"SELECT id, payload, k FROM {reader}('parts/**/*.{extension}', hive_partitioning=true{options})", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        await Assert.That(Array.ConvertAll(rows, static row => Convert.ToInt32(row["id"], System.Globalization.CultureInfo.InvariantCulture)))
            .IsEquivalentTo(Enumerable.Range(1, expected.Length));
        foreach (var row in rows)
        {
            var index = Convert.ToInt32(row["id"], System.Globalization.CultureInfo.InvariantCulture) - 1;
            await Assert.That(row["payload"]).IsEqualTo("value");
            await Assert.That(row["k"]).IsEqualTo(expected[index]);
        }

        var files = Directory.GetFiles(root.Combine("parts"), $"*.{extension}", SearchOption.AllDirectories);
        await Assert.That(files.Length).IsGreaterThan(0);
        foreach (var file in files)
        {
            var relative = Path.GetRelativePath(root.Path, file).Replace('\\', '/').Replace("'", "''", StringComparison.Ordinal);
            var physical = await root.Database.QueryFilesSqlAsync($"SELECT * FROM {reader}('{relative}', hive_partitioning=false{options})", CancellationToken.None).ToArrayAsync();
            await Assert.That(physical.Length).IsGreaterThan(0);
            foreach (var row in physical)
            {
                await Assert.That(row.Count).IsEqualTo(Two);
                await Assert.That(row.ContainsKey("k")).IsFalse();
            }
        }
    }

    /// <summary>Appends to existing and new multi-key partitions without replacing their rows.</summary>
    /// <param name="format">COPY format.</param>
    /// <param name="extension">Output extension.</param>
    /// <param name="reader">File reader.</param>
    /// <param name="options">Reader-specific options.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CSV", "csv", "read_csv", ", header=true")]
    [Arguments("JSON", "json", "read_ndjson", "")]
    [Arguments("PARQUET", "parquet", "read_parquet", "")]
    public async Task AppendsMultipleTypedPartitions(string format, string extension, string reader, string options)
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE src (id INTEGER, k VARCHAR, n INTEGER)");
        _ = await root.ExecuteAsync("INSERT INTO src VALUES (1,'east',9), (2,'west',10), (3,'east',9), (4,'north',NULL)");
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT * FROM src WHERE id <= 2) TO 'parts' (FORMAT {format}, PARTITION_BY (k, n))")).IsEqualTo((long)Two);
        await Assert.That(await root.ExecuteAsync($"COPY (SELECT * FROM src WHERE id > 2) TO 'parts' (FORMAT {format}, PARTITION_BY (k, n), APPEND true)")).IsEqualTo((long)Two);
        var rows = await root.Database.QueryFilesSqlAsync(
            $"SELECT id, k, n FROM {reader}('parts/**/*.{extension}', hive_partitioning=true, hive_types={{'n':'INTEGER'}}{options}) ORDER BY id",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(Two * Two);
        string[] keys = ["east", "west", "east", "north"];
        int?[] numbers = [9, 10, 9, null];
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(Convert.ToInt32(rows[index]["id"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(index + 1);
            await Assert.That(rows[index]["k"]).IsEqualTo(keys[index]);
            await Assert.That(rows[index]["n"]).IsEqualTo(numbers[index]);
        }
    }

    /// <summary>An existing partitioned destination is rejected without changing its content.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsExistingDirectoryByDefault()
    {
        using var root = new TransferRoot();
        const string copy = "COPY (SELECT 1 AS id, 'east' AS k) TO 'parts' (FORMAT CSV, PARTITION_BY (k))";
        await Assert.That(await root.ExecuteAsync(copy)).IsEqualTo(1L);
        await Assert.That(async () => await root.ExecuteAsync(copy)).Throws<IOException>();
        var rows = await root.Database.QueryFilesSqlAsync("SELECT id, k FROM read_csv('parts/**/*.csv', hive_partitioning=true, header=true)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(Convert.ToInt32(rows[0]["id"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(1);
        await Assert.That(rows[0]["k"]).IsEqualTo("east");
    }
}
