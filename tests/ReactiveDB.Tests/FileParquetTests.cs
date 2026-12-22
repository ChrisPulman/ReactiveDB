// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Parquet file relations through the file SQL entry point.</summary>
public sealed class FileParquetTests
{
    /// <summary>Measurement column name.</summary>
    private const string ReadingColumn = "reading";

    /// <summary>Second identifier.</summary>
    private const int Second = 2;

    /// <summary>Sample double value.</summary>
    private const double Reading = 1.5;

    /// <summary>Malformed file bytes.</summary>
    private static readonly byte[] InvalidBytes = [1, 0, 1];

    /// <summary>Scans all matching files and preserves numeric and nullable values.</summary>
    /// <param name="function">File table function alias.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("read_parquet")]
    [Arguments("parquet_scan")]
    public async Task GlobReadsTypedRows(string function)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await WriteAsync(Path.Combine(root.FullName, "a.parquet"), [Row(1, Reading)]);
            await WriteAsync(Path.Combine(root.FullName, "b.parquet"), [Row(Second, null)]);
            var db = new Database { FileTransferRoot = root.FullName };
            var rows = await db.QueryFilesSqlAsync($"SELECT id, big, reading, flag FROM {function}('*.parquet') ORDER BY id", CancellationToken.None).ToArrayAsync();
            await Assert.That(rows.Length).IsEqualTo(Second);
            await Assert.That(rows[0]["id"]).IsEqualTo(1);
            await Assert.That(rows[1]["id"]).IsEqualTo(Second);
            await Assert.That(rows[0]["big"]).IsEqualTo(1L);
            await Assert.That(rows[0][ReadingColumn]).IsEqualTo(Reading);
            await Assert.That(rows[1][ReadingColumn]).IsNull();
            await Assert.That((bool)rows[0]["flag"]!).IsTrue();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Reads an empty valid file and rejects malformed file contents.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task EmptyAndInvalidFiles()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            await WriteAsync(Path.Combine(root.FullName, "empty.parquet"), []);
            await File.WriteAllBytesAsync(Path.Combine(root.FullName, "invalid.parquet"), InvalidBytes, CancellationToken.None);
            var db = new Database { FileTransferRoot = root.FullName };
            var empty = await db.QueryFilesSqlAsync("SELECT id FROM read_parquet('empty.parquet')", CancellationToken.None).ToArrayAsync();
            await Assert.That(empty.Length).IsEqualTo(0);
            await Assert.That(async () => await db.QueryFilesSqlAsync("SELECT * FROM parquet_scan('invalid.parquet')", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Preserves nested lists and null elements through a file relation.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NestedListValues()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            ParquetField[] fields = [ParquetField.List("items", ParquetField.Scalar("element", typeof(int)))];
            IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { ["items"] = new object?[] { 1, null } }];
            await using (var stream = File.Create(Path.Combine(root.FullName, "nested.parquet")))
            {
                _ = await Parquet.WriteFieldsAsync(input.ToAsyncEnumerable(), fields, stream, ParquetCompression.Uncompressed, false, false, CancellationToken.None);
            }

            var db = new Database { FileTransferRoot = root.FullName };
            var row = await db.QueryFilesSqlAsync("SELECT items[1] AS first, items[2] AS missing FROM read_parquet('nested.parquet')", CancellationToken.None).SingleAsync();
            await Assert.That(row["first"]).IsEqualTo(1);
            await Assert.That(row["missing"]).IsNull();
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>Enumerates file rows with a consumer token distinct from the statement token.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DistinctLiveTokensAllowCompleteEnumeration()
    {
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        await using var stream = new MemoryStream();
        IReadOnlyDictionary<string, object?>[] input = [Row(1, Reading), Row(Second, null)];
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int), ["big"] = typeof(long), [ReadingColumn] = typeof(double), ["flag"] = typeof(bool) };
        _ = await Parquet.WriteAsync(input.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
        stream.Position = 0;
        var data = await SqlFileParquet.ReadAsync(stream, statement.Token);
        var rows = await data.Rows.ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(Second);
        await Assert.That(rows[0][0]).IsEqualTo(1);
        await Assert.That(rows[1][0]).IsEqualTo(Second);
        await Assert.That(rows[0][Second]).IsEqualTo(Reading);
        await Assert.That(rows[1][Second]).IsNull();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Creates a typed sample row.</summary>
    /// <param name="id">Identifier.</param>
    /// <param name="reading">Nullable measurement.</param>
    /// <returns>Sample row.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, object?> Row(int id, double? reading) => new Dictionary<string, object?> { ["id"] = id, ["big"] = (long)id, [ReadingColumn] = reading, ["flag"] = true };

    /// <summary>Writes a valid Parquet fixture.</summary>
    /// <param name="path">Output filename.</param>
    /// <param name="rows">Rows to encode.</param>
    /// <returns>Write completion.</returns>
    private static async Task WriteAsync(string path, IReadOnlyDictionary<string, object?>[] rows)
    {
        await using var stream = File.Create(path);
        var schema = new Dictionary<string, Type> { ["id"] = typeof(int), ["big"] = typeof(long), [ReadingColumn] = typeof(double), ["flag"] = typeof(bool) };
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), schema, stream, CancellationToken.None);
    }
}
