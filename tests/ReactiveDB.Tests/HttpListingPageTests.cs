// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks paginated object listings with opaque continuation tokens.</summary>
public sealed class HttpListingPageTests
{
    /// <summary>First continuation token.</summary>
    private const string FirstToken = "opaque%2F+one==";

    /// <summary>Second continuation token.</summary>
    private const string SecondToken = "next&/two";

    /// <summary>Third continuation token.</summary>
    private const string ThirdToken = "last<opaque>";

    /// <summary>Maximum pages permitted for the listing.</summary>
    private const int MaximumPages = 8;

    /// <summary>Number of pages returned by the fixture.</summary>
    private const int PageCount = 4;

    /// <summary>Number of matching entries in all pages.</summary>
    private const int MatchCount = 3;

    /// <summary>First entry byte length.</summary>
    private const long FirstLength = 3;

    /// <summary>Second entry byte length.</summary>
    private const long SecondLength = 7;

    /// <summary>Third entry byte length.</summary>
    private const long ThirdLength = 9;

    /// <summary>Callback-provided URLs for successive pages.</summary>
    private static readonly Uri[] Addresses =
    [
        new("https://example.invalid/bucket?page=first&sig=a"),
        new("https://example.invalid/bucket?page=second&sig=b"),
        new("https://example.invalid/bucket?page=third&sig=c"),
        new("https://example.invalid/bucket?page=fourth&sig=d"),
    ];

    /// <summary>Traverses empty and nonmatching pages and returns matching entries in page order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpaqueTokensContinueAcrossEmptyAndUnmatchedPages()
    {
        string[] pages =
        [
            Page(HttpListingFixture.Entry("folder/first.csv"), FirstToken),
            Page(string.Empty, SecondToken),
            Page(HttpListingFixture.Entry("folder/ignored.txt"), ThirdToken),
            Page(HttpListingFixture.Entry("folder/second.csv", SecondLength) + HttpListingFixture.Entry("third.csv", ThirdLength), null),
        ];
        List<string?> tokens = [];
        List<(HttpMethod Method, Uri? Address, string Encoding, string? Range)> requests = [];
        using var client = HttpFixture.Client(request =>
        {
            requests.Add((request.Method, request.RequestUri, request.Headers.AcceptEncoding.ToString(), request.Headers.Range?.ToString()));
            return HttpFixture.Full(Encoding.UTF8.GetBytes(pages[requests.Count - 1]));
        });
        ValueTask<Uri> Address(string? continuation, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            tokens.Add(continuation);
            return ValueTask.FromResult(Addresses[tokens.Count - 1]);
        }

        var entries = await HttpObject.ListS3Async(client, Address, "*.csv", MaximumPages, CancellationToken.None).ToArrayAsync();
        await Assert.That(tokens.Count).IsEqualTo(PageCount);
        await Assert.That(tokens[0]).IsNull();
        await Assert.That(tokens[1]).IsEqualTo(FirstToken);
        await Assert.That(tokens[2]).IsEqualTo(SecondToken);
        await Assert.That(tokens[3]).IsEqualTo(ThirdToken);
        await Assert.That(requests.Count).IsEqualTo(PageCount);
        for (var index = 0; index < requests.Count; index++)
        {
            await Assert.That(requests[index].Method).IsEqualTo(HttpMethod.Get);
            await Assert.That(requests[index].Address).IsEqualTo(Addresses[index]);
            await Assert.That(requests[index].Encoding).IsEqualTo("identity");
            await Assert.That(requests[index].Range).IsNull();
        }

        await Assert.That(entries.Length).IsEqualTo(MatchCount);
        await Assert.That(entries[0].Key).IsEqualTo("folder/first.csv");
        await Assert.That(entries[0].Length).IsEqualTo(FirstLength);
        await Assert.That(entries[1].Key).IsEqualTo("folder/second.csv");
        await Assert.That(entries[1].Length).IsEqualTo(SecondLength);
        await Assert.That(entries[2].Key).IsEqualTo("third.csv");
        await Assert.That(entries[2].Length).IsEqualTo(ThirdLength);
        foreach (var entry in entries)
        {
            await Assert.That(entry.ETag).IsEqualTo("\"v1\"");
        }
    }

    /// <summary>Creates a namespaced listing page with an optional opaque continuation token.</summary>
    /// <param name="entries">Encoded content elements.</param>
    /// <param name="next">Continuation token, or null on the final page.</param>
    /// <returns>The encoded XML document.</returns>
    private static string Page(string entries, string? next)
    {
        var truncated = next is null ? "false" : "true";
        var continuation = next is null ? string.Empty : $"<NextContinuationToken>{SecurityElement.Escape(next)}</NextContinuationToken>";
        return $"<ListBucketResult xmlns=\"http://s3.amazonaws.com/doc/2006-03-01/\"><IsTruncated>{truncated}</IsTruncated>{entries}{continuation}</ListBucketResult>";
    }
}
