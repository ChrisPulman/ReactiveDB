// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks valid listing sizes, optional metadata and pagination boundaries.</summary>
public sealed class HttpListingBoundaryTests
{
    /// <summary>Maximum objects permitted on one listing page.</summary>
    private const int MaximumObjects = 1000;

    /// <summary>Maximum permitted page budget.</summary>
    private const int MaximumPages = 10_000;

    /// <summary>Number of pages in the exact-budget fixture.</summary>
    private const int TwoPages = 2;

    /// <summary>Reads an ordinary bucket response with optional envelope fields and independent cancellation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IgnoresBucketMetadataAndCombinesTokens()
    {
        using var first = new CancellationTokenSource();
        using var second = new CancellationTokenSource();
        using var client = HttpFixture.Client(static _ => HttpListingFixture.Page("<Name>bucket</Name><Prefix/><MaxKeys>1000</MaxKeys>"));
        var listing = HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", 1, first.Token);
        await Assert.That(await listing.ToArrayAsync(second.Token)).IsEmpty();
    }

    /// <summary>Accepts exactly the maximum page width and preserves every object in order.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task AcceptsThousandObjects()
    {
        var xml = new StringBuilder();
        for (var index = 0; index < MaximumObjects; index++)
        {
            _ = xml.Append(HttpListingFixture.Entry(index.ToString(CultureInfo.InvariantCulture), index));
        }

        using var client = HttpFixture.Client(_ => HttpListingFixture.Page(xml.ToString()));
        var rows = await HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", 1, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(MaximumObjects);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index].Key).IsEqualTo(index.ToString(CultureInfo.InvariantCulture));
            await Assert.That(rows[index].Length).IsEqualTo((long)index);
            await Assert.That(rows[index].ETag).IsEqualTo("\"v1\"");
        }
    }

    /// <summary>Accepts both zero bytes and the greatest signed object size with ignored provider metadata.</summary>
    /// <param name="length">Valid boundary object size.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0L)]
    [Arguments(long.MaxValue)]
    public async Task AcceptsSizeBoundariesAndOptionalMetadata(long length)
    {
        const string optional = "<LastModified>2026-01-01T00:00:00Z</LastModified><StorageClass>STANDARD</StorageClass><Owner><ID>owner</ID><DisplayName>name</DisplayName></Owner>";
        var entry = HttpListingFixture.Entry("object", length).Replace("</Contents>", $"{optional}</Contents>", StringComparison.Ordinal);
        using var client = HttpFixture.Client(_ => HttpListingFixture.Page(entry));
        var rows = await HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", 1, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0].Key).IsEqualTo("object");
        await Assert.That(rows[0].Length).IsEqualTo(length);
        await Assert.That(rows[0].ETag).IsEqualTo("\"v1\"");
    }

    /// <summary>An empty bucket succeeds with either endpoint of the valid page-budget range.</summary>
    /// <param name="maxPages">Valid page budget.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(MaximumPages)]
    public async Task EmptyBucketSucceeds(int maxPages)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty);
        });
        var rows = await HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", maxPages, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>A terminal page at the exact configured page count completes without another request.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task CompletesAtExactPageBudget()
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return requests == 1
                ? HttpListingFixture.Page(HttpListingFixture.Entry("first"), "opaque-next")
                : HttpListingFixture.Page(HttpListingFixture.Entry("last"));
        });
        var rows = await HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", TwoPages, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(TwoPages);
        await Assert.That(rows[0].Key).IsEqualTo("first");
        await Assert.That(rows[1].Key).IsEqualTo("last");
        await Assert.That(requests).IsEqualTo(TwoPages);
    }
}
