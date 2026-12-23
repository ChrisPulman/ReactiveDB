// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact range protocol validation after a successful object probe.</summary>
public sealed class HttpObjectProtocolTests
{
    /// <summary>The ordinary fixture object length.</summary>
    private const long Total = 8;

    /// <summary>The requested starting byte.</summary>
    private const long Start = 2;

    /// <summary>The requested ending byte.</summary>
    private const long End = 4;

    /// <summary>The bounded requested payload length.</summary>
    private const int Count = 3;

    /// <summary>The number of requests including the probe.</summary>
    private const int Requests = 2;

    /// <summary>The first range payload byte.</summary>
    private const byte FirstByte = 20;

    /// <summary>The second range payload byte.</summary>
    private const byte SecondByte = 21;

    /// <summary>The final range payload byte.</summary>
    private const byte LastByte = 22;

    /// <summary>The untouched destination guard value.</summary>
    private const byte Guard = 99;

    /// <summary>The maximum accepted ordinary object length.</summary>
    private const long Maximum = 100;

    /// <summary>The case with an incorrect range start.</summary>
    private const int WrongStart = 0;

    /// <summary>The case with an incorrect range end.</summary>
    private const int WrongEnd = 1;

    /// <summary>The case without a content range.</summary>
    private const int MissingRange = 2;

    /// <summary>The case returning a whole-object status.</summary>
    private const int WholeResponse = 3;

    /// <summary>A successful range uses the strong probe validator and writes only the requested destination slice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactRangeAfterProbe()
    {
        var requests = 0;
        string? range = null;
        string? match = null;
        string? encoding = null;
        using var client = HttpFixture.Client(request =>
        {
            requests++;
            if (requests == 1)
            {
                return HttpFixture.Partial(0, Total, [0]);
            }

            range = request.Headers.Range?.ToString();
            match = request.Headers.IfMatch.ToString();
            encoding = request.Headers.AcceptEncoding.ToString();
            return HttpFixture.Partial(Start, Total, [FirstByte, SecondByte, LastByte]);
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, Maximum, CancellationToken.None);
        byte[] destination = [Guard, Guard, Guard, Guard, Guard];
        var read = await source.ReadAsync(Start, destination.AsMemory(1, Count), CancellationToken.None);
        await Assert.That(source.Length).IsEqualTo(Total);
        await Assert.That(read).IsEqualTo(Count);
        await Assert.That(requests).IsEqualTo(Requests);
        await Assert.That(range).IsEqualTo("bytes=2-4");
        await Assert.That(match).IsEqualTo("\"v1\"");
        await Assert.That(encoding).IsEqualTo("identity");
        await Assert.That(destination[0]).IsEqualTo(Guard);
        await Assert.That(destination[1]).IsEqualTo(FirstByte);
        await Assert.That(destination[(int)Start]).IsEqualTo(SecondByte);
        await Assert.That(destination[Count]).IsEqualTo(LastByte);
        await Assert.That(destination[(int)End]).IsEqualTo(Guard);
    }

    /// <summary>Incorrect range framing is rejected even after the object length and validator were successfully probed.</summary>
    /// <param name="malformation">The response framing error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(WrongStart)]
    [Arguments(WrongEnd)]
    [Arguments(MissingRange)]
    [Arguments(WholeResponse)]
    public async Task InvalidRangeAfterProbe(int malformation)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            if (requests == 1)
            {
                return HttpFixture.Partial(0, Total, [0]);
            }

            if (malformation == WholeResponse)
            {
                return HttpFixture.Full([FirstByte, SecondByte, LastByte]);
            }

            var response = HttpFixture.Partial(Start, Total, [FirstByte, SecondByte, LastByte]);
            response.Content.Headers.ContentRange = malformation switch
            {
                WrongStart => new(Start + 1, End, Total),
                WrongEnd => new(Start, End - 1, Total),
                _ => null,
            };
            return response;
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, Maximum, CancellationToken.None);
        var destination = new byte[Count];
        await Assert.That(async () => await source.ReadAsync(Start, destination, CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(Requests);
    }

    /// <summary>A maximal signed object length clips a last-byte read without overflowing or allocating the declared object.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MaximumLengthLastByteAndEof()
    {
        const long lastOffset = long.MaxValue - 1;
        const string expectedRange = "bytes=9223372036854775806-9223372036854775806";
        var requests = 0;
        string? range = null;
        using var client = HttpFixture.Client(request =>
        {
            requests++;
            if (requests == 1)
            {
                return HttpFixture.Partial(0, long.MaxValue, [0]);
            }

            range = request.Headers.Range?.ToString();
            return HttpFixture.Partial(lastOffset, long.MaxValue, [LastByte]);
        });
        var source = await HttpObject.OpenAsync(client, HttpFixture.Address, long.MaxValue, CancellationToken.None);
        byte[] destination = [Guard, Guard, Guard];
        var read = await source.ReadAsync(lastOffset, destination, CancellationToken.None);
        await Assert.That(source.Length).IsEqualTo(long.MaxValue);
        await Assert.That(read).IsEqualTo(1);
        await Assert.That(range).IsEqualTo(expectedRange);
        await Assert.That(destination[0]).IsEqualTo(LastByte);
        await Assert.That(destination[1]).IsEqualTo(Guard);
        await Assert.That(destination[Count - 1]).IsEqualTo(Guard);
        await Assert.That(await source.ReadAsync(long.MaxValue, destination, CancellationToken.None)).IsEqualTo(0);
        await Assert.That(requests).IsEqualTo(Requests);
    }
}
