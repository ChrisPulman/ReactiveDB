// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ORC export of strings and binary values.</summary>
public sealed class OrcExportTextTests
{
    /// <summary>Text field name.</summary>
    private const string TextColumn = "text";

    /// <summary>Binary field name.</summary>
    private const string BinaryColumn = "bytes";

    /// <summary>Rows in the varied-value fixture.</summary>
    private const int RowCount = 5;

    /// <summary>Rows per stripe for the varied-value fixture.</summary>
    private const int StripeRows = 2;

    /// <summary>Number of stripes produced by the varied-value fixture.</summary>
    private const int StripeCount = 3;

    /// <summary>Number of multibyte characters in the long string.</summary>
    private const int CharacterCount = 33_000;

    /// <summary>Length of the binary value crossing a varint byte boundary.</summary>
    private const int BinaryLength = 257;

    /// <summary>Schema shared by the text and binary fixtures.</summary>
    private static readonly OrcColumn[] Columns = [new(TextColumn, OrcColumnKind.String), new(BinaryColumn, OrcColumnKind.Binary)];

    /// <summary>Round-trips empty, null, Unicode and arbitrary binary data across stripe boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WritesStringsAndBytes()
    {
        var longText = $"{new string('é', CharacterCount)}😀";
        var longBytes = new byte[BinaryLength];
        longBytes[1] = byte.MaxValue;
        longBytes[^1] = 1;
        object?[][] expected =
        [
            [string.Empty, Array.Empty<byte>()],
            ["é😀日本\0end", new byte[] { 0, byte.MaxValue, 0, 1 }],
            [null, null],
            [longText, longBytes],
            [string.Empty, null],
        ];
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, Columns, expected.ToAsyncEnumerable(), StripeRows, CancellationToken.None);
        await Assert.That(stream.CanWrite).IsTrue();
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        await Assert.That(metadata.RowCount).IsEqualTo((ulong)RowCount);
        await Assert.That(metadata.Stripes.Count).IsEqualTo(StripeCount);
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await Assert.That(rows[index][TextColumn]).IsEqualTo(expected[index][0]);
            if (expected[index][1] is byte[] bytes)
            {
                await Assert.That((byte[])rows[index][BinaryColumn]!).IsEquivalentTo(bytes, TUnit.Assertions.Enums.CollectionOrdering.Matching);
            }
            else
            {
                await Assert.That(rows[index][BinaryColumn]).IsNull();
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects lone or mismatched UTF-16 surrogates instead of replacing them.</summary>
    /// <param name="text">Invalid UTF-16 string.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("\ud800")]
    [Arguments("\udc00")]
    [Arguments("before\ud800after")]
    [Arguments("\ud800\ud800")]
    public async Task RejectsMalformedSurrogates(string text)
    {
        object?[][] rows = [[text, Array.Empty<byte>()]];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(stream, Columns, rows.ToAsyncEnumerable(), StripeRows, CancellationToken.None))
            .Throws<InvalidDataException>();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>A single oversized binary payload fails before the writer copies it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsOversizedPayload()
    {
        const int limit = 64 * 1024 * 1024;
        object?[][] rows = [[null, GC.AllocateUninitializedArray<byte>(limit + 1)]];
        await using var stream = new MemoryStream();
        await Assert.That(async () => await OrcFile.WriteAsync(stream, Columns, rows.ToAsyncEnumerable()))
            .Throws<InvalidDataException>();
    }

    /// <summary>Consumes each reused row and byte array before the producer advances.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotsReusedInputBeforeAdvancing()
    {
        const int stripeCapacity = 10;
        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, Columns, ReusedRows(), stripeCapacity, CancellationToken.None);
        stream.Position = 0;
        var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(StripeRows);
        await Assert.That(rows[0][TextColumn]).IsEqualTo("first");
        await Assert.That(Convert.ToHexString((byte[])rows[0][BinaryColumn]!)).IsEqualTo("00FF00");
        await Assert.That(rows[1][TextColumn]).IsEqualTo("second");
        await Assert.That(Convert.ToHexString((byte[])rows[1][BinaryColumn]!)).IsEqualTo("7F0000");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Yields a shared row and byte array, mutating them before each subsequent advance.</summary>
    /// <returns>Rows that share their mutable storage.</returns>
    private static async IAsyncEnumerable<object?[]> ReusedRows()
    {
        await Task.CompletedTask;
        byte[] bytes = [0, byte.MaxValue, 0];
        object?[] row = ["first", bytes];
        yield return row;
        bytes[0] = 0x7f;
        bytes[1] = 0;
        row[0] = "second";
        yield return row;
        bytes[0] = 0;
        row[0] = "after";
    }
}
