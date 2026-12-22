// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks whole JSON values exposed through local object readers.</summary>
public sealed class WholeJsonObjectTests
{
    /// <summary>JSON type result column.</summary>
    private const string KindColumn = "kind";

    /// <summary>Filename result column.</summary>
    private const string FileColumn = "filename";

    /// <summary>Hive partition column.</summary>
    private const string PartitionColumn = "region";

    /// <summary>Rows across two files.</summary>
    private const int FileRows = 2;

    /// <summary>Arrays emit heterogeneous values without flattening their object fields.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ArrayRetainsHeterogeneousValues()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "mixed.json"), """[{"id":1},[2,3],7,"text",true,null]""");
            var database = new Database { FileTransferRoot = root };
            var rows = await database.QueryFilesSqlAsync("SELECT json_type(json) AS kind FROM read_json_objects('mixed.json')", CancellationToken.None).ToArrayAsync();
            string[] expected = ["OBJECT", "ARRAY", "UBIGINT", "VARCHAR", "BOOLEAN", "NULL"];
            await Assert.That(rows.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                await Assert.That(rows[index][KindColumn]).IsEqualTo(expected[index]);
            }
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>File lists preserve filenames and Hive partitions while JSON functions compose with joins.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ListsMetadataAndJsonJoinCompose()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(Path.Combine(root, "region=west"));
        _ = Directory.CreateDirectory(Path.Combine(root, "region=east"));
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "region=west", "a.json"), """[{"id":1,"name":"alpha"}]""");
            await File.WriteAllTextAsync(Path.Combine(root, "region=east", "b.json"), """[{"id":2,"name":"beta"}]""");
            var database = new Database { FileTransferRoot = root };
            _ = await database.ExecuteSqlAsync("CREATE TABLE labels (id INTEGER)", CancellationToken.None);
            _ = await database.ExecuteSqlAsync("INSERT INTO labels VALUES (1),(2)", CancellationToken.None);
            var rows = await database.QueryFilesSqlAsync(
                "SELECT j.filename, j.region, json_extract_string(j.json, '$.name') AS name "
                + "FROM read_json_objects(['region=west/a.json','region=east/b.json'], filename=true, hive_partitioning=true) j "
                + "JOIN labels l ON CAST(json_extract_string(j.json, '$.id') AS INTEGER) = l.id ORDER BY l.id",
                CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(FileRows);
            await Assert.That(rows[0][FileColumn]).IsEqualTo("region=west/a.json");
            await Assert.That(rows[1][FileColumn]).IsEqualTo("region=east/b.json");
            await Assert.That(rows[0][PartitionColumn]).IsEqualTo("west");
            await Assert.That(rows[1][PartitionColumn]).IsEqualTo("east");
            await Assert.That(rows[0]["name"]).IsEqualTo("alpha");
            await Assert.That(rows[1]["name"]).IsEqualTo("beta");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>Empty top-level arrays produce no values and retain a usable JSON column.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyArrayProducesNoRows()
    {
        var root = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(root);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root, "empty.json"), "[]");
            var database = new Database { FileTransferRoot = root };
            var rows = await database.QueryFilesSqlAsync("SELECT json FROM read_json_objects('empty.json')", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
