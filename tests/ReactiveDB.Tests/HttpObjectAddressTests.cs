// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks HTTP object address and limit guards without network access.</summary>
public sealed class HttpObjectAddressTests
{
    /// <summary>Positive object size limit for address tests.</summary>
    private const long MaximumBytes = 1024;

    /// <summary>Rejects null arguments before the message handler runs.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NullArgumentsAreRejected()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await Assert.That(static async () => await HttpObject.OpenAsync(null!, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await HttpObject.OpenAsync(client, null!, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await HttpObject.OpenAsync(null!, HttpFixture.Address, MaximumBytes, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Rejects unsafe or nonabsolute addresses without sending a request.</summary>
    /// <param name="address">Invalid URI text.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("data/file")]
    [Arguments("http://example.invalid/data")]
    [Arguments("http://localhost.example.invalid/data")]
    [Arguments("http://0.0.0.0/data")]
    [Arguments("https://user@example.invalid/data")]
    [Arguments("https://example.invalid/data#section")]
    [Arguments("file:///tmp/data")]
    [Arguments("ftp://example.invalid/data")]
    public async Task InvalidAddressesAreRejected(string address)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        var uri = new Uri(address, UriKind.RelativeOrAbsolute);
        await Assert.That(async () => await HttpObject.OpenAsync(client, uri, MaximumBytes, CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Allows HTTPS and HTTP loopback addresses with a fake message handler.</summary>
    /// <param name="address">Accepted URI text.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("https://example.invalid/data?token=hidden")]
    [Arguments("http://localhost/data")]
    [Arguments("http://127.0.0.1/data")]
    [Arguments("http://[::1]/data")]
    public async Task ValidAddressesReachHandler(string address)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        var result = await HttpObject.OpenAsync(client, new(address), MaximumBytes, CancellationToken.None);
        await Assert.That(result.Length).IsEqualTo(0L);
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Rejects nonpositive byte limits before issuing a request.</summary>
    /// <param name="maximum">Invalid byte limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(-1L)]
    [Arguments(long.MinValue)]
    public async Task NonpositiveLimitIsRejected(long maximum)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full([]);
        });
        await Assert.That(async () => await HttpObject.OpenAsync(client, HttpFixture.Address, maximum, CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(requests).IsEqualTo(0);
    }

    /// <summary>Accepts positive byte-limit extremes for an empty object.</summary>
    /// <param name="maximum">Valid byte limit.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(1L)]
    [Arguments(long.MaxValue)]
    public async Task PositiveLimitIsAccepted(long maximum)
    {
        using var client = HttpFixture.Client(static _ => HttpFixture.Full([]));
        var result = await HttpObject.OpenAsync(client, HttpFixture.Address, maximum, CancellationToken.None);
        await Assert.That(result.Length).IsEqualTo(0L);
    }
}
