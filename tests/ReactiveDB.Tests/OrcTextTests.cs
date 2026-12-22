// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks direct and dictionary ORC text streams.</summary>
public sealed class OrcTextTests
{
    /// <summary>String Kind.</summary>
    private const int StringKind = 7;

    /// <summary>Varchar Kind.</summary>
    private const int VarcharKind = 16;

    /// <summary>Char Kind.</summary>
    private const int CharKind = 17;

    /// <summary>Binary Kind.</summary>
    private const int BinaryKind = 8;

    /// <summary>Direct V2.</summary>
    private const int DirectV2 = 2;

    /// <summary>Dictionary V2.</summary>
    private const int DictionaryV2 = 3;

    /// <summary>Checks every text kind with both integer encodings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DirectText()
    {
        foreach (var kind in new[] { StringKind, VarcharKind, CharKind })
        {
            foreach (var encoding in new[] { 0, DirectV2 })
            {
                byte[] lengths = encoding == 0 ? [0xff, DirectV2] : [0x42, 0, 0x80];
                await using var stream = OrcFixture.Single(kind, 1, [0xc3, 0xa9], encoding, lengths: lengths);
                var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
                await Assert.That(rows.Length).IsEqualTo(1);
                await Assert.That(rows[0]["v"]).IsEqualTo("é");
            }
        }
    }

    /// <summary>Checks dictionary selection with both integer encodings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task DictionaryText()
    {
        foreach (var kind in new[] { StringKind, VarcharKind, CharKind })
        {
            foreach (var encoding in new[] { 1, DictionaryV2 })
            {
                byte[] indices = encoding == 1 ? [0xff, 0] : [0x40, 0, 0];
                byte[] lengths = encoding == 1 ? [0xff, DirectV2] : [0x42, 0, 0x80];
                await using var stream = OrcFixture.DictionaryColumn(kind, encoding, indices, lengths, [0xc3, 0xa9]);
                var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
                await Assert.That(rows[0]["v"]).IsEqualTo("é");
            }
        }
    }

    /// <summary>Checks arbitrary binary payloads with both length encodings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BinaryValues()
    {
        foreach (var encoding in new[] { 0, DirectV2 })
        {
            byte[] lengths = encoding == 0 ? [0xff, DirectV2] : [0x42, 0, 0x80];
            await using var stream = OrcFixture.Single(BinaryKind, 1, [0, 0xff], encoding, lengths: lengths);
            var rows = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
            var bytes = (byte[])rows[0]["v"]!;
            await Assert.That(bytes.Length).IsEqualTo(DirectV2);
            await Assert.That(bytes[0]).IsEqualTo((byte)0);
            await Assert.That(bytes[1]).IsEqualTo(byte.MaxValue);
        }
    }

    /// <summary>Rejects truncated text payloads and invalid dictionary references.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MalformedText()
    {
        await using var truncated = OrcFixture.Single(StringKind, 1, [0x61], lengths: [0xff, DirectV2]);
        await Assert.That(async () => await OrcFile.ReadAsync(truncated, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await using var invalidIndex = OrcFixture.DictionaryColumn(StringKind, 1, [0xff, 1], [0xff, 1], [0x61]);
        await Assert.That(async () => await OrcFile.ReadAsync(invalidIndex, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await using var missingLengths = OrcFixture.Single(BinaryKind, 1, [0x61]);
        await Assert.That(async () => await OrcFile.ReadAsync(missingLengths, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
