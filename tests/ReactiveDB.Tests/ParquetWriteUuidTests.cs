// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>UUID writer interoperability checks.</summary>
public sealed class ParquetWriteUuidTests
{
    /// <summary>Optional fixture row count.</summary>
    private const int RowCount = 2;

    /// <summary>Checks all codecs and checksum settings against network byte order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Roundtrip()
    {
        var uuid = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff");
        foreach (var codec in Enum.GetValues<ParquetCompression>())
        {
            foreach (var checksums in new[] { false, true })
            {
                await using var output = new MemoryStream();
                await Assert.That(await Parquet.WriteAsync(
                    Rows(uuid),
                    new Dictionary<string, Type> { ["x"] = typeof(Guid) },
                    output,
                    codec,
                    checksums,
                    CancellationToken.None)).IsEqualTo((long)RowCount);
                if (codec == ParquetCompression.Uncompressed)
                {
                    await Assert.That(Convert.ToHexString(output.ToArray()).Contains("00112233445566778899AABBCCDDEEFF", StringComparison.Ordinal)).IsTrue();
                }

                output.Position = 0;
                var rows = new List<object?>();
                await foreach (var row in Parquet.ReadAsync(output, CancellationToken.None))
                {
                    rows.Add(row["x"]);
                }

                await Assert.That(rows.Count).IsEqualTo(RowCount);
                await Assert.That(rows[0]).IsEqualTo(uuid);
                await Assert.That(rows[1]).IsNull();
            }
        }
    }

    /// <summary>Produces optional UUID rows.</summary>
    /// <param name="uuid">Known vector.</param>
    /// <returns>Input rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> Rows(Guid uuid)
    {
        await Task.CompletedTask;
        yield return new Dictionary<string, object?> { ["x"] = uuid };
        yield return new Dictionary<string, object?> { ["x"] = null };
    }
}
