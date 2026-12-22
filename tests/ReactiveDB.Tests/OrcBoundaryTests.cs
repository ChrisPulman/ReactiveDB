// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB.Tests;

/// <summary>Verifies ORC streaming limits and lifetime.</summary>
public sealed class OrcBoundaryTests
{
    /// <summary>Root type.</summary>
    private const int Root = 12;

    /// <summary>Signed integer type.</summary>
    private const int Integer = 3;

    /// <summary>Row index stream kind.</summary>
    private const int RowIndex = 6;

    /// <summary>Maximum count plus one.</summary>
    private const int TooMany = 1_000_001;

    /// <summary>Rejects short headers, invalid signatures and postscript offsets.</summary>
    /// <param name="hex">Malformed input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("01")]
    [Arguments("00000000")]
    [Arguments("4F524300")]
    [Arguments("4F5243FF")]
    public async Task InvalidFraming(string hex)
    {
        await using var stream = new MemoryStream(Convert.FromHexString(hex));
        await InvalidAsync(stream);
    }

    /// <summary>Rejects invalid column references, unknown stream kinds and boundary crossings.</summary>
    /// <param name="column">Column identifier.</param>
    /// <param name="kind">Stream type.</param>
    /// <param name="indexLength">Size of the stripe index area.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(2, 1, 0)]
    [Arguments(1, 9, 0)]
    [Arguments(1, 1, 1)]
    [Arguments(1, RowIndex, 0)]
    public async Task InvalidStream(int column, int kind, int indexLength)
    {
        await using var stream = OrcFixture.Create(
            1,
            [(Root, [1], ["v"]), (Integer, [], [])],
            [(column, kind, [0xff, 0x54])],
            [(0, 0), (0, 0)],
            indexLength: indexLength);
        await InvalidAsync(stream);
    }

    /// <summary>Checks stream descriptor lengths against the stripe size.</summary>
    /// <param name="length">Mutated stream length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    public async Task InvalidLength(int length)
    {
        const int lengthByte = 12;
        await using var stream = OrcFixture.Single(Integer, 1, [0xff, 0x54]);
        stream.GetBuffer()[lengthByte] = (byte)length;
        await InvalidAsync(stream);
    }

    /// <summary>Validates declared sizes before reading or allocating column values.</summary>
    /// <param name="count">Declared rows.</param>
    /// <param name="encoding">Encoding identifier.</param>
    /// <param name="entries">Dictionary entries.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(TooMany, 0, 0)]
    [Arguments(1, 4, 0)]
    [Arguments(1, 1, TooMany)]
    public async Task InvalidEncoding(int count, int encoding, int entries)
    {
        await using var stream = OrcFixture.Create(count, [(Root, [], [])], [], [(encoding, entries)]);
        await InvalidAsync(stream);
    }

    /// <summary>Checks indexes are skipped and stopping after the first record leaves the stream open.</summary>
    /// <param name="cancel">Whether to cancel midway.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task StopsDuringEnumeration(bool cancel)
    {
        const int count = 2;
        await using var stream = OrcFixture.Create(
            count,
            [(Root, [1], ["v"]), (Integer, [], [])],
            [(1, RowIndex, [0x00]), (1, 1, [0xfe, 0x02, 0x04])],
            [(0, 0), (0, 0)],
            indexLength: 1);
        using var cancellation = new CancellationTokenSource();
        await using (var reader = OrcFile.ReadAsync(stream).GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await reader.MoveNextAsync()).IsTrue();
            await Assert.That(reader.Current["v"]).IsEqualTo(1);
            if (cancel)
            {
                await cancellation.CancelAsync();
                await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
            }
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Rejects input without random access.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RequiresSeekableStream()
    {
        await using var source = new MemoryStream();
        await using var stream = new DeflateStream(source, CompressionMode.Decompress);
        await Assert.That(async () => await OrcFile.ReadAsync(stream).ToArrayAsync()).Throws<NotSupportedException>();
    }

    /// <summary>Enumerates a malformed file.</summary>
    /// <param name="stream">Invalid input.</param>
    /// <returns>Test completion.</returns>
    private static async Task InvalidAsync(Stream stream) =>
        await Assert.That(async () => await OrcFile.ReadAsync(stream).ToArrayAsync()).Throws<FormatException>();
}
