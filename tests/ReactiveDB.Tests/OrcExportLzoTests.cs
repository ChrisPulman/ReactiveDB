// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks LZO writer literal and repeated-run boundaries through binary columns.</summary>
public sealed class OrcExportLzoTests
{
    /// <summary>Binary field name.</summary>
    private const string ColumnName = "bytes";

    /// <summary>Largest tiny literal payload.</summary>
    private const int TinyLength = 20;

    /// <summary>Smallest repeated run.</summary>
    private const int MinimumRun = 4;

    /// <summary>Largest repeated run.</summary>
    private const int MaximumRun = 40;

    /// <summary>Largest trailing literal sequence.</summary>
    private const int MaximumTail = 5;

    /// <summary>Repeated byte distinct from the literal sequence.</summary>
    private const byte RunByte = 0xa5;

    /// <summary>Checks short values and extended literal/run lengths in separate stripes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RoundTripsLengthBoundaries()
    {
        int[] boundaries = [255, 256, 273, 512, 540, 1024];
        var values = new List<byte[]>();
        for (var index = 0; index < TinyLength + boundaries.Length; index++)
        {
            var length = index < TinyLength ? index + 1 : boundaries[index - TinyLength];
            var repeated = new byte[length];
            repeated.AsSpan().Fill(RunByte);
            values.Add(Literals(length));
            values.Add(repeated);
        }

        await RoundTripAsync(values);
    }

    /// <summary>Checks transitions between repeated runs and zero through five trailing literals.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RoundTripsMixedRunsAndTails()
    {
        var values = new List<byte[]>();
        for (var run = MinimumRun; run <= MaximumRun; run++)
        {
            for (var tail = 0; tail <= MaximumTail; tail++)
            {
                var prefix = MaximumTail + run + tail;
                var bytes = Literals(prefix + run + tail);
                bytes.AsSpan(MaximumTail, run).Fill(RunByte);
                bytes.AsSpan(prefix, run).Fill(byte.MaxValue);
                values.Add(bytes[..prefix]);
                values.Add(bytes);
            }
        }

        await RoundTripAsync(values);
    }

    /// <summary>Builds non-repeating adjacent literals.</summary>
    /// <param name="length">Payload size.</param>
    /// <returns>Test bytes.</returns>
    private static byte[] Literals(int length)
    {
        var bytes = new byte[length];
        for (var index = 0; index < length; index++)
        {
            bytes[index] = unchecked((byte)index);
        }

        return bytes;
    }

    /// <summary>Writes one binary value per stripe and verifies every decoded byte in order.</summary>
    /// <param name="values">Independent binary payloads.</param>
    /// <returns>Verification completion.</returns>
    private static async Task RoundTripAsync(List<byte[]> values)
    {
        const int blockSize = 1024;
        var options = new OrcWriteOptions { Compression = OrcCompression.Lzo, BlockSize = blockSize, StripeRows = 1 };
        var rows = new object?[values.Count][];
        for (var index = 0; index < values.Count; index++)
        {
            rows[index] = [values[index]];
        }

        await using var stream = new MemoryStream();
        await OrcFile.WriteAsync(stream, [new OrcColumn(ColumnName, OrcColumnKind.Binary)], rows.ToAsyncEnumerable(), options, CancellationToken.None);
        var metadata = OrcFile.ReadMetadata(stream.ToArray());
        await Assert.That(metadata.Stripes.Count).IsEqualTo(values.Count);
        stream.Position = 0;
        var actual = await OrcFile.ReadAsync(stream, CancellationToken.None).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(values.Count);
        for (var index = 0; index < values.Count; index++)
        {
            await Assert.That((byte[])actual[index][ColumnName]!).IsEquivalentTo(values[index], TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }
    }
}
