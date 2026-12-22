// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Streaming Avro writer container behavior.</summary>
public sealed class AvroWriterTests
{
    /// <summary>Row Count.</summary>
    private const int RowCount = 7;

    /// <summary>Schema for records with an integer identifier.</summary>
    private const string Schema = """{"type":"record","name":"Row","fields":[{"name":"id","type":"int"}]}""";

    /// <summary>Schema whose records consume no payload bytes.</summary>
    private const string EmptySchema = """{"type":"record","name":"Empty","fields":[]}""";

    /// <summary>Round trips full blocks and a partial final block.</summary>
    /// <param name="deflate">Whether compression is enabled.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task WritesMultipleBlocks(bool deflate)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, Records(RowCount), deflate, recordsPerBlock: 2, CancellationToken.None);
        await Assert.That(stream.CanWrite).IsTrue();
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index);
        }
    }

    /// <summary>Writes valid empty containers and zero-byte records.</summary>
    /// <param name="deflate">Whether compression is enabled.</param>
    /// <param name="count">Number of empty records.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(false, 5)]
    [Arguments(true, 5)]
    public async Task WritesEmptyRecords(bool deflate, int count)
    {
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, EmptySchema, Records(count, empty: true), deflate, recordsPerBlock: 2, CancellationToken.None);
        stream.Position = 0;
        var rows = await AvroFile.ReadAsync(stream).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(count);
        foreach (var row in rows)
        {
            await Assert.That(row.Count).IsEqualTo(0);
        }
    }

    /// <summary>Rejects missing required arguments and null records.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsNullArguments()
    {
        await using var stream = new MemoryStream();
        await Assert.That(static async () => await AvroFile.WriteAsync(null!, Schema, Records(0))).Throws<ArgumentNullException>();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, null!, Records(0))).Throws<ArgumentNullException>();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, null!)).Throws<ArgumentNullException>();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, NullRecord())).Throws<ArgumentNullException>();
    }

    /// <summary>Rejects invalid block record counts.</summary>
    /// <param name="count">Requested block capacity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(-1)]
    [Arguments(1_000_001)]
    public async Task RejectsBlockBounds(int count)
    {
        await using var stream = new MemoryStream();
        await Assert.That(async () => await AvroFile.WriteAsync(stream, Schema, Records(0), deflate: false, recordsPerBlock: count, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Observes cancellation before and during enumeration.</summary>
    /// <param name="preCanceled">Whether cancellation precedes writing.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ObservesCancellation(bool preCanceled)
    {
        await using var stream = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        if (preCanceled)
        {
            await cancellation.CancelAsync();
        }

        await Assert.That(async () => await AvroFile.WriteAsync(
            stream,
            Schema,
            CancelingRecords(cancellation),
            false,
            1,
            cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Produces deterministic fixture records.</summary>
    /// <param name="count">Number of records.</param>
    /// <param name="empty">Whether records have no fields.</param>
    /// <returns>The fixture records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Records(int count, bool empty = false)
    {
        await Task.CompletedTask;
        for (var index = 0; index < count; index++)
        {
            yield return empty ? new Dictionary<string, object?>() : new Dictionary<string, object?> { ["id"] = index };
        }
    }

    /// <summary>Produces a null record.</summary>
    /// <returns>The invalid fixture.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> NullRecord()
    {
        await Task.CompletedTask;
        yield return null!;
    }

    /// <summary>Cancels between two records without observing the token itself.</summary>
    /// <param name="cancellation">The writer cancellation source.</param>
    /// <returns>The fixture records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> CancelingRecords(CancellationTokenSource cancellation)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["id"] = 0 };
        await cancellation.CancelAsync();
        yield return new Dictionary<string, object?> { ["id"] = 1 };
    }
}
