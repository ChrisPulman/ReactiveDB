// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsigned bucket listing URLs preserve prefixes and opaque continuation tokens.</summary>
public sealed class HttpListingBucketTests
{
    /// <summary>Opaque continuation payload containing query delimiters and Unicode.</summary>
    private const string Continuation = "token + / ? 雪&=next";

    /// <summary>Exactly two pages.</summary>
    private const int PageCount = 2;

    /// <summary>Direct bucket overload percent-encodes each independent query value on every page.</summary>
    /// <param name="prefix">Literal listing prefix.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("folder + / ? 雪&=prefix")]
    public async Task BucketPrefixAndOpaqueTokenAreEscapedIndependentlyAsync(string prefix)
    {
        var requests = new List<Uri>();
        var methods = new List<HttpMethod>();
        using var client = HttpFixture.Client(request =>
        {
            requests.Add(request.RequestUri!);
            methods.Add(request.Method);
            return requests.Count == 1
                ? HttpListingFixture.Page(HttpListingFixture.Entry("first"), Continuation)
                : HttpListingFixture.Page(HttpListingFixture.Entry("second"));
        });
        var entries = await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Bucket,
            prefix,
            "*",
            PageCount,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(entries.Length).IsEqualTo(PageCount);
        await Assert.That(entries[0].Key).IsEqualTo("first");
        await Assert.That(entries[1].Key).IsEqualTo("second");
        await Assert.That(requests.Count).IsEqualTo(PageCount);
        var query = $"?list-type=2&encoding-type=url&prefix={Uri.EscapeDataString(prefix)}";
        await Assert.That(requests[0].Query).IsEqualTo(query);
        await Assert.That(requests[1].Query).IsEqualTo($"{query}&continuation-token={Uri.EscapeDataString(Continuation)}");
        for (var index = 0; index < requests.Count; index++)
        {
            await Assert.That(methods[index]).IsEqualTo(HttpMethod.Get);
            await Assert.That(requests[index].GetLeftPart(UriPartial.Path))
                .IsEqualTo(HttpListingFixture.Bucket.GetLeftPart(UriPartial.Path));
        }
    }

    /// <summary>Empty prefixes remain explicit without inventing a continuation parameter on a terminal page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyPrefixTerminalPageUsesSingleGetAsync()
    {
        Uri? requested = null;
        var calls = 0;
        using var client = HttpFixture.Client(request =>
        {
            calls++;
            requested = request.RequestUri;
            return HttpListingFixture.Page(string.Empty);
        });
        var entries = await HttpObject.ListS3Async(
            client,
            HttpListingFixture.Bucket,
            string.Empty,
            "*",
            1,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(entries.Length).IsEqualTo(0);
        await Assert.That(calls).IsEqualTo(1);
        await Assert.That(requested!.Query).IsEqualTo("?list-type=2&encoding-type=url&prefix=");
    }
}
