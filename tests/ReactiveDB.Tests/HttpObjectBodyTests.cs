// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks HTTP range response bodies and content encodings.</summary>
public sealed class HttpObjectBodyTests
{
    /// <summary>Maximum permitted object length.</summary>
    private const int MaximumBytes = 100;

    /// <summary>Length of the remotely addressed object.</summary>
    private const int ObjectLength = 4;

    /// <summary>Offset of the requested data range.</summary>
    private const int RangeOffset = 1;

    /// <summary>Last byte of the requested data range.</summary>
    private const int RangeEnd = 2;

    /// <summary>Number of bytes requested after the probe.</summary>
    private const int RangeLength = 2;

    /// <summary>Expected requests for an object followed by one range read.</summary>
    private const int RequestCount = 2;

    /// <summary>Strong entity tag for the fixture.</summary>
    private const string EntityTag = "\"v1\"";

    /// <summary>Uncompressed content encoding.</summary>
    private const string Identity = "identity";

    /// <summary>Gzip content encoding.</summary>
    private const string Gzip = "gzip";

    /// <summary>Brotli content encoding.</summary>
    private const string Brotli = "br";

    /// <summary>Probe response body.</summary>
    private static readonly byte[] ProbeBytes = [1];

    /// <summary>Oversized probe response body.</summary>
    private static readonly byte[] LongProbeBytes = [1, 2];

    /// <summary>Short range response body.</summary>
    private static readonly byte[] ShortRangeBytes = [2];

    /// <summary>Valid range response body.</summary>
    private static readonly byte[] RangeBytes = [2, 3];

    /// <summary>Oversized range response body.</summary>
    private static readonly byte[] LongRangeBytes = [2, 3, 4];

    /// <summary>Rejects short or long partial bodies even when Content-Length is absent.</summary>
    /// <param name="probe">Whether the malformed body is sent by the initial probe.</param>
    /// <param name="tooLong">Whether the body is long rather than short.</param>
    /// <param name="hasLength">Whether the response declares a content length.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, false, false)]
    [Arguments(true, false, true)]
    [Arguments(true, true, false)]
    [Arguments(true, true, true)]
    [Arguments(false, false, false)]
    [Arguments(false, false, true)]
    [Arguments(false, true, false)]
    [Arguments(false, true, true)]
    public async Task RejectsWrongPartialBodyLength(bool probe, bool tooLong, bool hasLength)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            var first = requests == 0;
            requests++;
            if (first && !probe)
            {
                return Partial(0, 0, ProbeBytes, hasLength: true);
            }

            var bytes = (first, tooLong) switch
            {
                (true, true) => LongProbeBytes,
                (true, false) => [],
                (false, true) => LongRangeBytes,
                _ => ShortRangeBytes,
            };

            return Partial(first ? 0 : RangeOffset, first ? 0 : RangeEnd, bytes, hasLength);
        });
        if (probe)
        {
            await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None))
                .Throws<InvalidDataException>();
            await Assert.That(requests).IsEqualTo(1);
        }
        else
        {
            var source = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
            var destination = new byte[RangeLength];
            await Assert.That(async () => await source.ReadAsync(RangeOffset, destination, CancellationToken.None))
                .Throws<InvalidDataException>();
            await Assert.That(requests).IsEqualTo(RequestCount);
        }
    }

    /// <summary>Rejects encoded responses but permits explicit identity at either request stage.</summary>
    /// <param name="probe">Whether the encoding is applied to the probe.</param>
    /// <param name="encoding">Content-Encoding value.</param>
    /// <param name="accepted">Whether that encoding is permitted.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(true, Gzip, false)]
    [Arguments(false, Gzip, false)]
    [Arguments(true, Brotli, false)]
    [Arguments(false, Brotli, false)]
    [Arguments(true, Identity, true)]
    [Arguments(false, Identity, true)]
    public async Task ValidatesContentEncoding(bool probe, string encoding, bool accepted)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            var first = requests == 0;
            requests++;
            var response = first
                ? Partial(0, 0, ProbeBytes, hasLength: true)
                : Partial(RangeOffset, RangeEnd, RangeBytes, hasLength: true);
            if (first == probe)
            {
                response.Content.Headers.ContentEncoding.Add(encoding);
            }

            return response;
        });

        if (probe && !accepted)
        {
            await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None))
                .Throws<InvalidDataException>();
            await Assert.That(requests).IsEqualTo(1);
            return;
        }

        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        var destination = new byte[RangeLength];
        if (!accepted)
        {
            await Assert.That(async () => await source.ReadAsync(RangeOffset, destination, CancellationToken.None))
                .Throws<InvalidDataException>();
        }
        else
        {
            var read = await source.ReadAsync(RangeOffset, destination, CancellationToken.None);
            await Assert.That(read).IsEqualTo(RangeLength);
            await Assert.That(destination.AsSpan().SequenceEqual(RangeBytes)).IsTrue();
        }

        await Assert.That(requests).IsEqualTo(RequestCount);
    }

    /// <summary>Builds a partial response with an independently specified body and range.</summary>
    /// <param name="start">Declared first byte.</param>
    /// <param name="end">Declared last byte.</param>
    /// <param name="body">Actual response bytes.</param>
    /// <param name="hasLength">Whether to declare the actual content length.</param>
    /// <returns>The response message.</returns>
    private static HttpResponseMessage Partial(long start, long end, byte[] body, bool hasLength)
    {
        var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(body) };
        response.Headers.ETag = new(EntityTag);
        response.Content.Headers.ContentRange = new(start, end, ObjectLength);
        response.Content.Headers.ContentLength = hasLength ? body.Length : null;
        return response;
    }
}
