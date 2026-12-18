// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies caller stream source binding boundaries.</summary>
public sealed class ParquetSourceBindingTests
{
    /// <summary>Rejects spoofed or additional physical sources.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task RejectsSpoofing()
    {
        await using var stream = new MemoryStream();
        string[] queries =
        [
            "SELECT 1 FROM other -- read_parquet('input')",
            "SELECT 1 FROM other /* outer /* read_parquet('input') */ end */",
            "SELECT read_parquet('input') FROM other",
            "SELECT 'FROM' AS text, read_parquet('input') FROM other",
            "SELECT 1 FROM read_parquet('input') UNION ALL SELECT 1 FROM other",
            "SELECT 1 FROM read_parquet('input') UNION ALL SELECT 1 FROM input",
            "SELECT 1 FROM read_parquet('input') JOIN parquet_metadata('input') ON true",
            "SELECT 1 FROM read_parquet('input') JOIN parquet_file_metadata('input') ON true",
            "SELECT 1 FROM parquet_metadata('input') JOIN parquet_file_metadata('input') ON true",
            "SELECT 1 FROM \"read_parquet('input')\"",
            "WITH outer_items AS (WITH hidden AS (SELECT i FROM read_parquet('input')) SELECT i FROM hidden) SELECT i FROM hidden",
            "SELECT 1)",
            "SELECT 1) x",
            "SELECT 1 FROM (",
            "SELECT 1, 2",
            "RECURSIVE",
            "SELECT RECURSIVE",
            "WITH fake AS (SELECT i FROM fake) SELECT i FROM read_parquet('input')",
            "WITH fake AS (SELECT \"(\" AS value FROM fake) SELECT i FROM read_parquet('input')",
            "WITH fake AS (SELECT \" ) \" AS value FROM fake) SELECT i FROM read_parquet('input')",
            "WITH first AS (SELECT i FROM second), second AS (SELECT i FROM read_parquet('input')) SELECT i FROM first",
        ];
        foreach (var query in queries)
        {
            await Assert.That(() => stream.QueryParquetAsync(query, default)).Throws<FormatException>();
        }
    }

    /// <summary>Preserves aliases, comments, casing and common table expressions.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task AcceptsSources()
    {
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["i"] = typeof(int) }, stream, default);
        const string query = "SELECT i FROM read_parquet('input') UNION ALL SELECT i FROM PARQUET_SCAN /* nested /* comment */ end */ ('input')";
        const int expectedRows = 2;
        var result = await stream.QueryParquetAsync(query, default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(expectedRows);
        result = await stream.QueryParquetAsync("WITH items AS (SELECT i FROM parquet_scan('input')) SELECT i FROM items", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        result = await stream.QueryParquetAsync("WITH RECURSIVE items AS (SELECT i FROM parquet_scan('input')) SELECT i FROM items", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        result = await stream.QueryParquetAsync("WITH items(value) AS MATERIALIZED (SELECT i FROM parquet_scan('input')) SELECT value FROM items", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        result = await stream.QueryParquetAsync("SELECT i FROM (SELECT i FROM read_parquet('input')) t", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        result = await stream.QueryParquetAsync("SELECT extract(year FROM DATE '2026-01-01') AS year FROM read_parquet('input')", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        result = await stream.QueryParquetAsync("SELECT current_query() AS query FROM read_parquet('input')", default).ToArrayAsync();
        await Assert.That(result[0]["query"]).IsEqualTo("SELECT current_query() AS query FROM input");
        result = await stream.QueryParquetAsync("SELECT 'FROM read_parquet(''input'')' AS text FROM parquet_scan('input')", default).ToArrayAsync();
        await Assert.That(result[0]["text"]).IsEqualTo("FROM read_parquet('input')");
        result = await stream.QueryParquetAsync("FROM read_parquet('input') SELECT i", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        result = await stream.QueryParquetAsync("WITH items AS (FROM parquet_scan('input') SELECT i) SELECT i FROM items", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
        await Assert.That(stream.CanRead).IsTrue();
        result = await stream.QueryParquetAsync("WITH dätá AS (SELECT i FROM parquet_scan('input')) SELECT i FROM dätá", default).ToArrayAsync();
        await Assert.That(result.Length).IsEqualTo(1);
    }

    /// <summary>Supplies one row.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["i"] = 1 };
    }
}
