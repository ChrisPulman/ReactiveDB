// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks real wide values against the fixed read limits. These tests run alone because each one holds more than 64 MiB.</summary>
[NotInParallel]
public sealed class ParquetWideValueTests
{
    /// <summary>Wide column name.</summary>
    private const string Column = "body";

    /// <summary>Rows of the reported export.</summary>
    private const int RowCount = 1024;

    /// <summary>Characters in each value of the reported export.</summary>
    private const int Width = 70_000;

    /// <summary>Largest page that the reader accepts.</summary>
    private const int PageLimit = 67_108_864;

    /// <summary>Exports and imports a complete database whose wide column holds more than one page can store.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabaseRoundTrip()
    {
        using var root = new TransferRoot();
        _ = await root.ExecuteAsync("CREATE TABLE notes (id INTEGER PRIMARY KEY, body VARCHAR)");
        _ = await root.ExecuteAsync($"INSERT INTO notes SELECT i, repeat(chr(97 + i % 26), {Width}) FROM range({RowCount}) AS source(i)");
        _ = await root.ExecuteAsync("EXPORT DATABASE 'exported' (FORMAT parquet)");
        var target = root.Create();
        _ = await target.ExecuteSqlAsync("IMPORT DATABASE 'exported'", CancellationToken.None);
        const string summary = "SELECT count(*) AS rows, sum(length(body)) AS characters, count(DISTINCT body) AS letters FROM notes";
        await Assert.That(await TransferRoot.RowsAsync(target.Current, summary)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, summary));
        const string sample = "SELECT id, substr(body, 1, 1) AS first FROM notes WHERE id IN (0, 700, 1023) ORDER BY id";
        await Assert.That(await TransferRoot.RowsAsync(target.Current, sample)).IsEquivalentTo(await TransferRoot.RowsAsync(root.Database.Current, sample));
    }

    /// <summary>Writes the same volume as Zstandard pages, which previously failed with an unrelated argument error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZstandardRoundTrip()
    {
        var text = new string('z', Width);
        var rows = Enumerable.Repeat<IReadOnlyDictionary<string, object?>>(new Dictionary<string, object?> { [Column] = text }, RowCount);
        await using var stream = new MemoryStream();
        _ = await Parquet.WriteAsync(rows.ToAsyncEnumerable(), Schema(), stream, ParquetCompression.Zstandard, CancellationToken.None);
        stream.Position = 0;
        var count = 0;
        await foreach (var row in Parquet.ReadAsync(stream, CancellationToken.None))
        {
            count += (string?)row[Column] == text ? 1 : 0;
        }

        await Assert.That(count).IsEqualTo(RowCount);
    }

    /// <summary>A single value above the page limit fails clearly and leaves no file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SingleValueLimit()
    {
        using var root = new TransferRoot();
        var rows = new[] { new Dictionary<string, object?> { [Column] = new string('x', PageLimit + 1) } };
        var error = await Assert.ThrowsAsync<ArgumentException>(() =>
            Parquet.ExportAsync(rows.ToAsyncEnumerable(), Schema(), root.Combine("wide.parquet"), CancellationToken.None).AsTask());
        await Assert.That(error!.Message).Contains("'body'");
        await Assert.That(error.Message).Contains("67108864 bytes");
        await Assert.That(Directory.GetFileSystemEntries(root.Path)).IsEmpty();
        var compressed = await Assert.ThrowsAsync<ArgumentException>(() =>
            Parquet.WriteAsync(rows.ToAsyncEnumerable(), Schema(), Stream.Null, ParquetCompression.Zstandard, CancellationToken.None).AsTask());
        await Assert.That(compressed!.Message).IsEqualTo(error.Message);
    }

    /// <summary>Creates the wide text schema.</summary>
    /// <returns>One optional text column.</returns>
    private static Dictionary<string, Type> Schema() => new() { [Column] = typeof(string) };
}
