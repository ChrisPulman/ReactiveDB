// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks empty HTTP objects, end-of-file reads and offset validation.</summary>
public sealed class HttpObjectEmptyTests
{
    /// <summary>Maximum trusted object size.</summary>
    private const long MaximumBytes = 64;

    /// <summary>Length of the nonempty fixture.</summary>
    private const int PayloadLength = 3;

    /// <summary>First byte of the nonempty fixture.</summary>
    private const byte FirstByte = 10;

    /// <summary>Second byte of the nonempty fixture.</summary>
    private const byte SecondByte = 20;

    /// <summary>Final byte of the nonempty fixture.</summary>
    private const byte LastByte = 30;

    /// <summary>A 416 with an exact unsatisfied zero-length range represents an empty object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsatisfiedZeroLengthIsEmpty()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return Unsatisfied("bytes */0");
        });
        var item = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        await Assert.That(item.Length).IsEqualTo(0L);
        await Assert.That(await item.ReadAsync(0, new byte[1], CancellationToken.None)).IsEqualTo(0);
        await Assert.That(await item.ReadAsync(0, Memory<byte>.Empty, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Only an exact bytes-unsatisfied range with zero total is accepted for 416.</summary>
    /// <param name="header">Invalid or missing Content-Range header.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("bytes */1")]
    [Arguments("bytes */*")]
    [Arguments("bytes 0-0/0")]
    [Arguments("items */0")]
    [Arguments("bytes */0, bytes */0")]
    public async Task InvalidUnsatisfiedRangeIsRejected(string? header)
    {
        using var client = HttpFixture.Client(_ => Unsatisfied(header));
        await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None))
            .Throws<InvalidDataException>();
    }

    /// <summary>A full 200 response can materialize an empty object without an entity tag.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyFullResponseIsBuffered()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        var item = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        await Assert.That(item.Length).IsEqualTo(0L);
        await Assert.That(await item.ReadAsync(0, new byte[1], CancellationToken.None)).IsEqualTo(0);
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>EOF and zero-length reads do not issue a second request for buffered or ranged objects.</summary>
    /// <param name="buffered">Whether the server returns a complete 200 response.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EndOfNonemptyObject(bool buffered)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return buffered ? HttpFixture.Full([FirstByte, SecondByte, LastByte]) : HttpFixture.Partial(0, PayloadLength, [FirstByte]);
        });
        var item = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        await Assert.That(item.Length).IsEqualTo((long)PayloadLength);
        await Assert.That(await item.ReadAsync(PayloadLength, new byte[1], CancellationToken.None)).IsEqualTo(0);
        await Assert.That(await item.ReadAsync(0, Memory<byte>.Empty, CancellationToken.None)).IsEqualTo(0);
        if (buffered)
        {
            var bytes = new byte[PayloadLength];
            await Assert.That(await item.ReadAsync(PayloadLength - 1, bytes, CancellationToken.None)).IsEqualTo(1);
            await Assert.That(bytes[0]).IsEqualTo(LastByte);
        }

        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Invalid offsets fail even when the destination is empty and never trigger another request.</summary>
    /// <param name="empty">Whether the object has zero length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OffsetOutsideObjectIsRejected(bool empty)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return empty ? Unsatisfied("bytes */0") : HttpFixture.Partial(0, PayloadLength, [FirstByte]);
        });
        var item = await HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes, CancellationToken.None);
        await Assert.That(async () => await item.ReadAsync(-1, Memory<byte>.Empty, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await item.ReadAsync(item.Length + 1, Memory<byte>.Empty, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(async () => await item.ReadAsync(long.MaxValue, new byte[1], CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Creates an unsatisfied response with a caller-specified raw content range.</summary>
    /// <param name="header">Content-Range value, or null to omit it.</param>
    /// <returns>Owned response message.</returns>
    private static HttpResponseMessage Unsatisfied(string? header)
    {
        var response = new HttpResponseMessage(HttpStatusCode.RequestedRangeNotSatisfiable) { Content = new ByteArrayContent([]) };
        if (header is not null)
        {
            _ = response.Content.Headers.TryAddWithoutValidation("Content-Range", header);
        }

        return response;
    }
}
