// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks valid HTTP range reads and their request headers.</summary>
public sealed class HttpObjectRangeTests
{
    /// <summary>Size of the remote object.</summary>
    private const int TotalLength = 10;

    /// <summary>Maximum permitted object length.</summary>
    private const int MaximumLength = 100;

    /// <summary>Offset of the first random read.</summary>
    private const int FirstOffset = 2;

    /// <summary>Offset of the overlapping random read.</summary>
    private const int SecondOffset = 4;

    /// <summary>Offset of the final, clamped read.</summary>
    private const int LastOffset = 8;

    /// <summary>Number of bytes requested by each overlapping read.</summary>
    private const int ReadSize = 4;

    /// <summary>Request number of the first range read.</summary>
    private const int FirstReadRequest = 2;

    /// <summary>Request number of the second range read.</summary>
    private const int SecondReadRequest = 3;

    /// <summary>Expected number of HTTP requests including the probe.</summary>
    private const int ExpectedRequests = 4;

    /// <summary>Length of the oversized final destination.</summary>
    private const int LastBufferSize = 5;

    /// <summary>Expected count of bytes at the end of the object.</summary>
    private const int Remaining = 2;

    /// <summary>Sentinel used to detect writes beyond the returned byte count.</summary>
    private const byte Sentinel = 255;

    /// <summary>Overlapping reads use exact ranges and the probe ETag; reads at EOF do not issue requests.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverlappingReadsUseValidatedExactRanges()
    {
        List<(string? Range, string Match, string Encoding)> requests = [];
        using var client = HttpFixture.Client(request =>
        {
            requests.Add((request.Headers.Range?.ToString(), request.Headers.IfMatch.ToString(), request.Headers.AcceptEncoding.ToString()));
            return requests.Count switch
            {
                1 => HttpFixture.Partial(0, TotalLength, [0]),
                FirstReadRequest => HttpFixture.Partial(FirstOffset, TotalLength, Values(FirstOffset, ReadSize)),
                SecondReadRequest => HttpFixture.Partial(SecondOffset, TotalLength, Values(SecondOffset, ReadSize)),
                ExpectedRequests => HttpFixture.Partial(LastOffset, TotalLength, Values(LastOffset, Remaining)),
                _ => throw new InvalidOperationException("Unexpected HTTP request."),
            };
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumLength);
        await Assert.That(source.Length).IsEqualTo((long)TotalLength);

        var first = new byte[ReadSize];
        var second = new byte[ReadSize];
        var last = new byte[LastBufferSize];
        Array.Fill(last, Sentinel);
        await Assert.That(await source.ReadAsync(FirstOffset, first)).IsEqualTo(ReadSize);
        await Assert.That(await source.ReadAsync(SecondOffset, second)).IsEqualTo(ReadSize);
        await Assert.That(await source.ReadAsync(LastOffset, last)).IsEqualTo(Remaining);
        for (var index = 0; index < ReadSize; index++)
        {
            await Assert.That(first[index]).IsEqualTo((byte)(FirstOffset + index));
            await Assert.That(second[index]).IsEqualTo((byte)(SecondOffset + index));
        }

        for (var index = 0; index < Remaining; index++)
        {
            await Assert.That(last[index]).IsEqualTo((byte)(LastOffset + index));
        }

        for (var index = Remaining; index < last.Length; index++)
        {
            await Assert.That(last[index]).IsEqualTo(Sentinel);
        }

        await Assert.That(await source.ReadAsync(TotalLength, last)).IsEqualTo(0);
        await Assert.That(await source.ReadAsync(FirstOffset, Memory<byte>.Empty)).IsEqualTo(0);
        await Assert.That(requests.Count).IsEqualTo(ExpectedRequests);
        await Assert.That(requests[0].Range).IsEqualTo("bytes=0-0");
        await Assert.That(requests[0].Match).IsEqualTo(string.Empty);
        await Assert.That(requests[1].Range).IsEqualTo("bytes=2-5");
        await Assert.That(requests[2].Range).IsEqualTo("bytes=4-7");
        await Assert.That(requests[3].Range).IsEqualTo("bytes=8-9");
        foreach (var request in requests)
        {
            await Assert.That(request.Encoding).IsEqualTo("identity");
        }

        for (var index = 1; index < requests.Count; index++)
        {
            await Assert.That(requests[index].Match).IsEqualTo("\"v1\"");
        }
    }

    /// <summary>Creates deterministic payload bytes matching their object offsets.</summary>
    /// <param name="offset">First object offset.</param>
    /// <param name="count">Number of bytes.</param>
    /// <returns>Payload for the requested range.</returns>
    private static byte[] Values(int offset, int count)
    {
        var values = new byte[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = (byte)(offset + index);
        }

        return values;
    }
}
