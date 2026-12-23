// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks bounded buffering when a server ignores a range request.</summary>
public sealed class HttpObjectFallbackTests
{
    /// <summary>Number of fixture bytes.</summary>
    private const int PayloadLength = 5;

    /// <summary>Offset of the final partial read.</summary>
    private const int TailOffset = 2;

    /// <summary>Number of available bytes in the final partial read.</summary>
    private const int TailLength = 3;

    /// <summary>Limit smaller than the fixture payload.</summary>
    private const int TooSmall = 4;

    /// <summary>Sentinel for destination bytes outside the read.</summary>
    private const byte Sentinel = 0xcc;

    /// <summary>Binary fixture, including zero and high bytes.</summary>
    private static readonly byte[] Payload = [0, 1, 0x7f, 0x80, 0xff];

    /// <summary>Expected partial read and untouched destination tail.</summary>
    private static readonly byte[] Tail = [0x7f, 0x80, 0xff, Sentinel, Sentinel];

    /// <summary>Buffers a complete response with or without a declared content length.</summary>
    /// <param name="knownLength">Whether the server declares its content length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BuffersFullResponses(bool knownLength)
    {
        var calls = 0;
        string? range = null;
        string? encoding = null;
        long? length = null;
        using var client = HttpFixture.Client(request =>
        {
            calls++;
            range = request.Headers.Range?.ToString();
            encoding = request.Headers.AcceptEncoding.ToString();
            var response = FullResponse(Payload, knownLength);
            length = response.Content.Headers.ContentLength;
            return response;
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, PayloadLength, CancellationToken.None);
        await Assert.That(range).IsEqualTo("bytes=0-0");
        await Assert.That(encoding).IsEqualTo("identity");
        if (knownLength)
        {
            await Assert.That(length).IsEqualTo((long)PayloadLength);
        }
        else
        {
            await Assert.That(length).IsNull();
        }

        await Assert.That(source.Length).IsEqualTo((long)PayloadLength);
        var all = new byte[PayloadLength];
        await Assert.That(await source.ReadAsync(0, all, CancellationToken.None)).IsEqualTo(PayloadLength);
        await Assert.That(all.AsSpan().SequenceEqual(Payload)).IsTrue();
        var tail = new byte[PayloadLength];
        Array.Fill(tail, Sentinel);
        await Assert.That(await source.ReadAsync(TailOffset, tail, CancellationToken.None)).IsEqualTo(TailLength);
        await Assert.That(tail.AsSpan().SequenceEqual(Tail)).IsTrue();
        await Assert.That(await source.ReadAsync(PayloadLength, tail, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>Rejects full bodies above the configured budget even without a content length.</summary>
    /// <param name="knownLength">Whether the server declares its content length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OversizedFullResponsesAreRejected(bool knownLength)
    {
        var calls = 0;
        using var client = HttpFixture.Client(_ =>
        {
            calls++;
            return FullResponse(Payload, knownLength);
        });
        await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, TooSmall, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>An empty full response is a valid buffered object without further requests.</summary>
    /// <param name="knownLength">Whether the server declares its content length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EmptyFullResponsesAreReadable(bool knownLength)
    {
        var calls = 0;
        using var client = HttpFixture.Client(_ =>
        {
            calls++;
            return FullResponse([], knownLength);
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, PayloadLength, CancellationToken.None);
        await Assert.That(source.Length).IsEqualTo(0L);
        await Assert.That(await source.ReadAsync(0, new byte[1], CancellationToken.None)).IsEqualTo(0);
        await Assert.That(calls).IsEqualTo(1);
    }

    /// <summary>Reads across the initial allocation boundary without trusting a missing length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChunkedResponseGrowsAtTheExactBudget()
    {
        const int size = 17_001;
        const byte marker = 55;
        var payload = new byte[size];
        payload[^1] = marker;
        using var client = HttpFixture.Client(_ => FullResponse(payload, false));
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, size);
        await using var stream = source.OpenRead();
        await stream.FlushAsync(CancellationToken.None);
        await Assert.That(() => stream.Read(Span<byte>.Empty)).Throws<NotSupportedException>();
        var copy = new byte[size];
        await stream.ReadExactlyAsync(copy, CancellationToken.None);
        await Assert.That(copy.AsSpan().SequenceEqual(payload)).IsTrue();
    }

    /// <summary>Rejects an unsupported scheme before the default transport sends a request.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DefaultOpenRejectsUnsupportedScheme() =>
        await Assert.That(static () => HttpObject.OpenAsync(new("file:///local"), PayloadLength)).Throws<ArgumentException>();

    /// <summary>Creates either a length-declared response or a chunked response of unknown length.</summary>
    /// <param name="bytes">Response body.</param>
    /// <param name="knownLength">Whether to expose the content length.</param>
    /// <returns>Full response.</returns>
    private static HttpResponseMessage FullResponse(byte[] bytes, bool knownLength)
    {
        if (knownLength)
        {
            return HttpFixture.Full(bytes);
        }

        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new NonSeekableInput(bytes)) };
        response.Headers.TransferEncodingChunked = true;
        return response;
    }

    /// <summary>Hides the payload length from <see cref="StreamContent"/>.</summary>
    /// <param name="bytes">Response body.</param>
    private sealed class NonSeekableInput(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
