// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.Tests;

/// <summary>Checks independent temporal file fixtures and schema consistency.</summary>
public sealed class ArrowTemporalFileTests
{
    /// <summary>Timestamp Tag.</summary>
    private const byte TimestampTag = 10;

    /// <summary>Microsecond unit tag.</summary>
    private const short Microseconds = 2;

    /// <summary>IPC metadata version.</summary>
    private const short Version = 4;

    /// <summary>Trailer Size.</summary>
    private const int TrailerSize = 10;

    /// <summary>Reads a timestamp through both public file readers.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task ReadsTimestampFile()
    {
        await using var file = new MemoryStream(CreateFile(false));
        var rows = await ArrowIpc.ReadFileAsync(file, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["v"]).IsEqualTo(DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified));
        var batch = await ArrowIpc.ReadFileBatchesAsync(file, CancellationToken.None).SingleAsync();
        await Assert.That(batch.GetValue(0, 0)).IsEqualTo(DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified));
        await Assert.That(file.CanRead).IsTrue();
    }

    /// <summary>Rejects a footer whose timestamp unit differs from the initial schema.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsFooterTemporalMismatch()
    {
        await using var file = new MemoryStream(CreateFile(true));
        await Assert.That(async () => await ArrowIpc.ReadFileAsync(file, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await ArrowIpc.ReadFileBatchesAsync(file, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects a missing or overlapped opening schema before reading any rows.</summary>
    /// <param name="missing">Whether to terminate the stream at the schema prefix.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task RejectsInvalidOpeningSchema(bool missing)
    {
        var bytes = CreateFile(false, !missing);
        if (missing)
        {
            bytes.AsSpan(sizeof(long) + sizeof(int), sizeof(int)).Clear();
        }

        await using var file = new MemoryStream(bytes);
        await Assert.That(async () => await ArrowIpc.ReadFileAsync(file, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Creates a timestamp file without using the production writer.</summary>
    /// <param name="mismatch">Whether the footer changes the timestamp unit.</param>
    /// <param name="overlap">Whether the first block overlaps the schema.</param>
    /// <returns>Complete file bytes.</returns>
    private static byte[] CreateFile(bool mismatch, bool overlap = false)
    {
        var field = ArrowFlatBuilder.Field("v", TimestampTag, false);
        field[3] = new SortedDictionary<int, object> { [0] = Microseconds };
        var schemaFrame = ArrowFlatBuilder.SchemaFrame(field);
        var footerField = ArrowFlatBuilder.Field("v", TimestampTag, false);
        footerField[3] = new SortedDictionary<int, object> { [0] = (short)(mismatch ? 1 : Microseconds) };
        var body = new byte[sizeof(long)];
        var metadata = ArrowFlatBuilder.Message(ArrowFlatBuilder.RecordBatchType, ArrowFlatBuilder.Batch(1, [1, 0], [0, 0, 0, sizeof(long)]), body.Length);
        var record = ArrowFlatBuilder.Frame(metadata, body);
        var footer = ArrowFlatWriter.Build(new()
        {
            [0] = Version,
            [1] = ArrowFlatBuilder.Schema(footerField),
            [3] = new ArrowFlatStructs(1, [(overlap ? 0 : sizeof(long)) + schemaFrame.Length, sizeof(long) + metadata.Length, body.Length]),
        });
        var trailer = new byte[TrailerSize];
        BinaryPrimitives.WriteInt32LittleEndian(trailer, footer.Length);
        "ARROW1"u8.CopyTo(trailer.AsSpan(sizeof(int)));
        return [.. "ARROW1"u8, 0, 0, .. schemaFrame, .. record, .. footer, .. trailer];
    }
}
