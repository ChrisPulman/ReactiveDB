// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Queries caller-owned Parquet streams.</summary>
public sealed class ParquetMetadataQueryTests
{
    /// <summary>Checks metadata projections, filters, counts and cancellation.</summary>
    /// <returns>The verification task.</returns>
    [Test]
    public async Task QueriesMetadata()
    {
        const string metadataSql = "SELECT * FROM parquet_metadata('input')";
        await using var stream = new MemoryStream();
        await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["i"] = typeof(int) }, stream, default);
        await foreach (var row in stream.QueryParquetAsync("SELECT num_rows AS total FROM parquet_file_metadata('input') WHERE format_version > 0", default))
        {
            await Assert.That(row["total"]).IsEqualTo(1L);
        }

        await foreach (var row in stream.QueryParquetAsync("SELECT COUNT(*) AS total FROM parquet_metadata('input') WHERE num_values = 1", default))
        {
            await Assert.That(Convert.ToInt64(row["total"])).IsEqualTo(1L);
        }

        await foreach (var row in stream.QueryParquetAsync(metadataSql, default))
        {
            await Assert.That(row["path_in_schema"]).IsEqualTo("i");
        }

        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        await using (var iterator = stream.QueryParquetAsync(metadataSql, first.Token).GetAsyncEnumerator(second.Token))
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        }

        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        await Assert.That(async () =>
        {
            await foreach (var row in stream.QueryParquetAsync(metadataSql, canceled.Token))
            {
                _ = row;
            }
        }).Throws<OperationCanceledException>();
        await Assert.That(() => stream.QueryParquetAsync("SELECT * FROM parquet_metadata('elsewhere')", default)).Throws<FormatException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Provides one row.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["i"] = 1 };
    }
}
