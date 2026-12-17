// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks optional stored page checksums.</summary>
public sealed class ParquetWriteChecksumTests
{
    /// <summary>Checks codecs, signed checksum values and corruption.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Checksums()
    {
        var negative = false;
        foreach (var codec in Enum.GetValues<ParquetCompression>())
        {
            await using var output = new MemoryStream();
            await Parquet.WriteAsync(Rows(), new Dictionary<string, Type> { ["x"] = typeof(int) }, output, codec, true, CancellationToken.None);
            var bytes = output.ToArray();
            var offset = 4;
            var header = ParquetCompact.Read(bytes, ref offset);
            var checksum = Convert.ToInt32(header[4]);
            negative |= checksum < 0;
            var body = bytes.AsSpan(offset, Convert.ToInt32(header[3])).ToArray();
            await Assert.That(unchecked((uint)checksum)).IsEqualTo(ParquetGzip.Checksum(body));
            output.Position = 0;
            var count = 0;
            await foreach (var row in Parquet.ReadAsync(output, CancellationToken.None))
            {
                await Assert.That(row["x"]).IsEqualTo(1);
                count++;
            }

            await Assert.That(count).IsEqualTo(1);
            bytes[offset] ^= 1;
            await using var corrupted = new MemoryStream(bytes);
            await Assert.ThrowsAsync<FormatException>(async () =>
            {
                await foreach (var row in Parquet.ReadAsync(corrupted, CancellationToken.None))
                {
                    _ = row;
                }
            });
        }

        await Assert.That(negative).IsTrue();
    }

    /// <summary>Produces one row.</summary>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows()
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = 1 };
    }
}
