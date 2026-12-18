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
        var file = await stream.QueryParquetAsync("SELECT * FROM parquet_file_metadata('input') WHERE format_version > 0", default).SingleAsync();
        await Assert.That(file["num_rows"]).IsEqualTo(1L);
        await Assert.That(file["num_columns"]).IsEqualTo(1L);
        var count = await stream.QueryParquetAsync("SELECT COUNT(*) AS total FROM parquet_metadata('input') WHERE num_values = 1", default).SingleAsync();
        await Assert.That(Convert.ToInt64(count["total"])).IsEqualTo(1L);
        var column = await stream.QueryParquetAsync(metadataSql, default).SingleAsync();
        await Assert.That(column["path_in_schema"]).IsEqualTo("i");
        await Assert.That(column["dictionary_page_offset"]).IsNull();
        var empty = await stream.QueryParquetAsync("SELECT * FROM parquet_metadata('input') WHERE num_values = 0", default).ToArrayAsync();
        await Assert.That(empty).IsEmpty();
        const string mixed = "SELECT * FROM parquet_file_metadata('input') f JOIN read_parquet('input') d ON true";
        await Assert.That(async () => await stream.QueryParquetAsync(mixed, default).ToArrayAsync()).Throws<FormatException>();

        const string repeated = "SELECT num_rows FROM parquet_file_metadata('input') UNION ALL SELECT num_rows FROM PARQUET_FILE_METADATA ('input')";
        var repeatedRows = await stream.QueryParquetAsync(repeated, default).ToArrayAsync();
        const int expectedRows = 2;
        await Assert.That(repeatedRows.Length).IsEqualTo(expectedRows);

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
