// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks managed export preservation of wide Arrow binary and text fields.</summary>
public sealed class ArrowWideExportTests
{
    /// <summary>Preserves wide schema metadata, payload bytes and nullable rows through both IPC containers.</summary>
    /// <param name="kind">Arrow field type identifier.</param>
    /// <param name="file">Whether to write an IPC file.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((byte)19, false)]
    [Arguments((byte)19, true)]
    [Arguments((byte)20, false)]
    [Arguments((byte)20, true)]
    [Arguments((byte)15, false)]
    [Arguments((byte)15, true)]
    public async Task PreservesManagedWideValues(byte kind, bool file)
    {
        const int rows = 3;
        const byte fixedBinaryKind = 15;
        const byte largeTextKind = 20;
        const int binaryWidth = 2;
        const int finalRow = 2;
        const int textByteLength = 3;
        const byte nullPayloadFirst = 7;
        const byte nullPayloadLast = 8;
        const byte finalPayloadFirst = 3;
        const byte highBit = 128;
        const byte validOuterRows = 5;
        var fixedWidth = kind == fixedBinaryKind;
        var data = fixedWidth ? new byte[] { 1, byte.MaxValue, nullPayloadFirst, nullPayloadLast, finalPayloadFirst, highBit } : "éZ"u8.ToArray();
        await using var input = new MemoryStream(ArrowWideFixture.Stream(
            kind,
            rows,
            data,
            offsets: fixedWidth ? null : [0, binaryWidth, binaryWidth, textByteLength],
            width: fixedWidth ? binaryWidth : null,
            validity: [validOuterRows],
            nullCount: 1));
        var batch = await ArrowIpc.ReadBatchesAsync(input, CancellationToken.None).SingleAsync();
        await using var output = new MemoryStream();
        var count = file
            ? await ArrowIpc.WriteFileAsync(batch, output, CancellationToken.None)
            : await ArrowIpc.WriteStreamAsync(batch, output, CancellationToken.None);
        await Assert.That(count).IsEqualTo((long)rows);
        output.Position = 0;
        var actual = file
            ? await ArrowIpc.ReadFileBatchesAsync(output, CancellationToken.None).SingleAsync()
            : await ArrowIpc.ReadBatchesAsync(output, CancellationToken.None).SingleAsync();
        await Assert.That(actual.Fields.SequenceEqual(batch.Fields)).IsTrue();
        await Assert.That(actual.Fields[0].LargeOffsets).IsEqualTo(!fixedWidth);
        await Assert.That(actual.Fields[0].FixedBinaryWidth).IsEqualTo(fixedWidth ? (int?)binaryWidth : null);
        await Assert.That(actual.GetName(0)).IsEqualTo("v");
        await Assert.That(actual.Length).IsEqualTo(rows);
        await Assert.That(actual.GetValue(1, 0)).IsNull();
        if (kind == largeTextKind)
        {
            await Assert.That(actual.GetValue(0, 0)).IsEqualTo("é");
            await Assert.That(actual.GetValue(finalRow, 0)).IsEqualTo("Z");
        }
        else
        {
            var first = (byte[])actual.GetValue(0, 0)!;
            var last = (byte[])actual.GetValue(finalRow, 0)!;
            await Assert.That(first.SequenceEqual(fixedWidth ? new byte[] { 1, byte.MaxValue } : "é"u8.ToArray())).IsTrue();
            await Assert.That(last.SequenceEqual(fixedWidth ? new byte[] { finalPayloadFirst, highBit } : "Z"u8.ToArray())).IsTrue();
        }
    }
}
