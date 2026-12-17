// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Queries caller-owned Parquet streams.</summary>
public sealed class ParquetQueryTests
{
    /// <summary>Checks filtering, projection aliases, aggregates, and empty schema binding.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesStream()
    {
        await using var stream = new MemoryStream();
        var schema = new Dictionary<string, Type> { ["i"] = typeof(int) };
        await Parquet.WriteAsync(Rows(), schema, stream, default);
        var result = new List<IReadOnlyDictionary<string, object?>>();
        await foreach (var row in stream.QueryParquetAsync("SELECT i AS value FROM read_parquet('input') WHERE i = 1", default))
        {
            result.Add(row);
        }

        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using (var iterator = stream.QueryParquetAsync("SELECT i FROM read_parquet('input')", first.Token).GetAsyncEnumerator(second.Token))
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        }

        await Assert.That(result.Count).IsEqualTo(1);
        await Assert.That(result[0]["value"]).IsEqualTo(1);
        result.Clear();
        await foreach (var row in stream.QueryParquetAsync("SELECT COUNT(*) AS total FROM parquet_scan('input')", default))
        {
            result.Add(row);
        }

        await Assert.That(Convert.ToInt64(result[0]["total"])).IsEqualTo(1L);
        await using var empty = new MemoryStream();
        await Parquet.WriteAsync(Empty(), schema, empty, default);
        result.Clear();
        await foreach (var row in empty.QueryParquetAsync("SELECT i FROM read_parquet('input')", default))
        {
            result.Add(row);
        }

        await Assert.That(result.Count).IsEqualTo(0);
    }

    /// <summary>Rejects missing references and leaves quoted function text intact.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task ValidatesBinding()
    {
        await using var stream = new MemoryStream();
        await Assert.That(() => stream.QueryParquetAsync(null!, default)).Throws<ArgumentNullException>();
        await Assert.That(() => stream.QueryParquetAsync("SELECT 'read_parquet(''input'')' FROM input", default)).Throws<FormatException>();
        await Assert.That(() => stream.QueryParquetAsync("SELECT 1 FROM read_parquet('other')", default)).Throws<FormatException>();
        await Assert.That(() => stream.QueryParquetAsync("SELECT 1 FROM \"read_parquet('input')\"", default)).Throws<FormatException>();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["i"] = typeof(int) }, stream, default);
        await foreach (var row in stream.QueryParquetAsync("SELECT 'ok' AS text, i FROM parquet_scan('input')", default))
        {
            await Assert.That(row["text"]).IsEqualTo("ok");
            await Assert.That(row["i"]).IsEqualTo(1);
        }
    }

    /// <summary>Provides one row.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["i"] = 1 };
    }

    /// <summary>Provides an empty source.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Empty()
    {
        await Task.CompletedTask;
        yield break;
    }
}
