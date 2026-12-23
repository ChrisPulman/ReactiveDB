// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks that listed object versions cannot change before opening.</summary>
public sealed class HttpListingVersionTests
{
    /// <summary>The listed object key.</summary>
    private const string Key = "sensor";

    /// <summary>The listed object length.</summary>
    private const long DataLength = 3;

    /// <summary>A changed object length.</summary>
    private const long ChangedLength = 4;

    /// <summary>The allowed object length.</summary>
    private const long MaximumLength = 64;

    /// <summary>Maximum listing pages for this fixture.</summary>
    private const int MaximumPages = 1;

    /// <summary>The expected number of requests including the listing.</summary>
    private const int RequestCount = 2;

    /// <summary>The expected strong entity tag.</summary>
    private const string Tag = "\"v1\"";

    /// <summary>Opening a listed entry rejects changed or unavailable representations without leaking its address.</summary>
    /// <param name="scenario">Invalid data probe response.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("changed-tag")]
    [Arguments("changed-length")]
    [Arguments("missing-tag")]
    [Arguments("precondition")]
    [Arguments("timeout")]
    public async Task ListedVersionMismatchIsRejected(string scenario)
    {
        var requests = 0;
        string? range = null;
        string? match = null;
        using var client = HttpFixture.Client(request =>
        {
            requests++;
            if (requests == 1)
            {
                return HttpListingFixture.Page(HttpListingFixture.Entry(Key));
            }

            range = request.Headers.Range?.ToString();
            match = request.Headers.IfMatch.ToString();
            return InvalidResponse(scenario);
        });
        var entries = await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Address,
            "*",
            MaximumPages,
            CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(entries.Length).IsEqualTo(1);
        await Assert.That(entries[0].Key).IsEqualTo(Key);
        await Assert.That(entries[0].Length).IsEqualTo(DataLength);
        await Assert.That(entries[0].ETag).IsEqualTo(Tag);

        var failure = await Assert.That(async () => await entries[0].OpenAsync(
            HttpFixture.Address,
            MaximumLength,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.InnerException).IsNull();
        await Assert.That(failure.Message.Contains("hidden", StringComparison.Ordinal)).IsFalse();
        await Assert.That(requests).IsEqualTo(RequestCount);
        await Assert.That(range).IsEqualTo("bytes=0-0");
        await Assert.That(match).IsEqualTo(Tag);
    }

    /// <summary>Creates an invalid probe response or a transport timeout.</summary>
    /// <param name="scenario">Failure variant.</param>
    /// <returns>The invalid response.</returns>
    /// <exception cref="TaskCanceledException">The test transport times out.</exception>
    private static HttpResponseMessage InvalidResponse(string scenario)
    {
        if (scenario == "timeout")
        {
            throw new TaskCanceledException("hidden");
        }

        if (scenario == "precondition")
        {
            return new(HttpStatusCode.PreconditionFailed);
        }

        var response = scenario switch
        {
            "changed-tag" => HttpFixture.Partial(0, DataLength, [0], "v2"),
            "changed-length" => HttpFixture.Partial(0, ChangedLength, [0]),
            _ => HttpFixture.Partial(0, DataLength, [0]),
        };
        if (scenario == "missing-tag")
        {
            response.Headers.ETag = null;
        }

        return response;
    }
}
