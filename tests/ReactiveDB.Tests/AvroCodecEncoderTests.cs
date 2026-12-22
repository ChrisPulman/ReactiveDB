// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Snappy encoding through the public Avro writer.</summary>
public sealed class AvroCodecEncoderTests
{
    /// <summary>Record containing arbitrary binary data.</summary>
    private const string Schema = """{"type":"record","name":"BinarySample","fields":[{"name":"v","type":"bytes"}]}""";

    /// <summary>Payload beyond the two-byte copy offset range.</summary>
    private const int PayloadLength = 70_003;

    /// <summary>Pattern width producing repeated short and long matches.</summary>
    private const int PatternWidth = 17;

    /// <summary>Round trips literals, overlapping matches, and distant repeated sequences.</summary>
    /// <param name="patterned">Whether to use a repeated pattern instead of random literals.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SnappyRoundTripsBinaryPayload(bool patterned)
    {
        const int repeatedPrefixLength = 128;
        const int tailLength = 131;
        var payload = new byte[PayloadLength];
        System.Security.Cryptography.RandomNumberGenerator.Fill(payload);
        if (patterned)
        {
            for (var index = 0; index < payload.Length; index++)
            {
                payload[index] = (byte)(index % PatternWidth);
            }
        }
        else
        {
            payload.AsSpan(0, repeatedPrefixLength).CopyTo(payload.AsSpan(payload.Length - tailLength));
        }

        IReadOnlyDictionary<string, object?>[] input = [new Dictionary<string, object?> { ["v"] = payload }];
        await using var stream = new MemoryStream();
        await AvroFile.WriteAsync(stream, Schema, input.ToAsyncEnumerable(), AvroCodec.Snappy, CancellationToken.None);
        stream.Position = 0;
        var row = await AvroFile.ReadAsync(stream, CancellationToken.None).SingleAsync(CancellationToken.None);
        await Assert.That(Convert.ToHexString((byte[])row["v"]!)).IsEqualTo(Convert.ToHexString(payload));
    }
}
