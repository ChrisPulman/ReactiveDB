// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks async-only object streams expose independent seekable cursors.</summary>
public sealed class HttpObjectStreamTests
{
    /// <summary>Object byte count.</summary>
    private const int Length = 6;

    /// <summary>Read buffer width.</summary>
    private const int Width = 2;

    /// <summary>Third byte value.</summary>
    private const byte Three = 3;

    /// <summary>Last byte value.</summary>
    private const byte Last = 5;

    /// <summary>Both asynchronous read overloads honor beginning, current and end seeks.</summary>
    /// <param name="buffered">Whether the server returns a materialized object.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task AsyncReadsHonorAllSeekOriginsAsync(bool buffered)
    {
        using var client = HttpFixture.Client(request => Respond(request, buffered));
        var value = await HttpObject.OpenAsync(client, HttpFixture.Address, Length);
        await using var stream = value.OpenRead();
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanSeek).IsTrue();
        await Assert.That(stream.CanWrite).IsFalse();
        await Assert.That(stream.Length).IsEqualTo((long)Length);
        await Assert.That(stream.Seek(Width, SeekOrigin.Begin)).IsEqualTo((long)Width);
        var bytes = new byte[Width];
        Func<byte[], int, int, CancellationToken, Task<int>> arrayRead = stream.ReadAsync;
        await Assert.That(await arrayRead(bytes, 0, Width, CancellationToken.None)).IsEqualTo(Width);
        await Assert.That(bytes[0]).IsEqualTo((byte)Width);
        await Assert.That(bytes[1]).IsEqualTo(Three);
        await Assert.That(stream.Seek(-1, SeekOrigin.Current)).IsEqualTo((long)Three);
        await Assert.That(await stream.ReadAsync(bytes.AsMemory(0, 1), CancellationToken.None)).IsEqualTo(1);
        await Assert.That(bytes[0]).IsEqualTo(Three);
        await Assert.That(stream.Seek(-1, SeekOrigin.End)).IsEqualTo((long)Last);
        await Assert.That(await arrayRead(bytes, 0, Width, CancellationToken.None)).IsEqualTo(1);
        await Assert.That(bytes[0]).IsEqualTo(Last);
        await Assert.That(await stream.ReadAsync(bytes.AsMemory(), CancellationToken.None)).IsEqualTo(0);
        await Assert.That(stream.Position).IsEqualTo((long)Length);
        await Assert.That(() => stream.Read(bytes, 0, 1)).Throws<NotSupportedException>();
    }

    /// <summary>Disposing one cursor asynchronously does not close another cursor or the object itself.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CursorsAndAsyncDisposalAreIndependentAsync()
    {
        using var client = HttpFixture.Client(static request => Respond(request, false));
        var value = await HttpObject.OpenAsync(client, HttpFixture.Address, Length);
        var first = value.OpenRead();
        await using var second = value.OpenRead();
        var bytes = new byte[Width];
        await Assert.That(await first.ReadAsync(bytes.AsMemory())).IsEqualTo(Width);
        await Assert.That(second.Position).IsEqualTo(0L);
        await first.DisposeAsync();
        await Assert.That(async () => await first.ReadAsync(bytes.AsMemory())).Throws<ObjectDisposedException>();
        Func<byte[], int, int, CancellationToken, Task<int>> arrayRead = second.ReadAsync;
        await Assert.That(await arrayRead(bytes, 0, Width, CancellationToken.None)).IsEqualTo(Width);
        await Assert.That(bytes[0]).IsEqualTo((byte)0);
        await Assert.That(bytes[1]).IsEqualTo((byte)1);
        await using var third = value.OpenRead();
        await Assert.That(third.Position).IsEqualTo(0L);
    }

    /// <summary>Serves deterministic bytes through either full materialization or exact requested ranges.</summary>
    /// <param name="request">Outgoing request.</param>
    /// <param name="buffered">Whether to ignore ranges and send the full object.</param>
    /// <returns>In-memory response.</returns>
    private static HttpResponseMessage Respond(HttpRequestMessage request, bool buffered)
    {
        if (buffered)
        {
            return HttpFixture.Full([0, 1, Width, Three, Width + Width, Last]);
        }

        using var range = request.Headers.Range!.Ranges.GetEnumerator();
        _ = range.MoveNext();
        var start = range.Current.From!.Value;
        var end = range.Current.To!.Value;
        var bytes = new byte[checked((int)(end - start + 1))];
        for (var index = 0; index < bytes.Length; index++)
        {
            bytes[index] = checked((byte)(start + index));
        }

        return HttpFixture.Partial(start, Length, bytes);
    }
}
