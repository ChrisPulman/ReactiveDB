// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks strict listing pagination metadata and bounded continuation traversal.</summary>
public sealed class HttpListingTokenTests
{
    /// <summary>Rejects missing, duplicated or inconsistent pagination fields.</summary>
    /// <param name="fields">Malformed pagination elements.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("<IsTruncated/>")]
    [Arguments("<IsTruncated>1</IsTruncated>")]
    [Arguments("<IsTruncated>maybe</IsTruncated>")]
    [Arguments("<IsTruncated>false</IsTruncated><IsTruncated>false</IsTruncated>")]
    [Arguments("<IsTruncated>true</IsTruncated>")]
    [Arguments("<IsTruncated>true</IsTruncated><NextContinuationToken/>")]
    [Arguments("<IsTruncated>false</IsTruncated><NextContinuationToken>extra</NextContinuationToken>")]
    [Arguments("<IsTruncated>true</IsTruncated><NextContinuationToken>a</NextContinuationToken><NextContinuationToken>b</NextContinuationToken>")]
    public async Task InvalidPaginationFieldsAreRejected(string fields)
    {
        var requests = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpFixture.Full(Encoding.UTF8.GetBytes($"<ListBucketResult>{fields}</ListBucketResult>"));
        });
        const int pages = 3;
        await Assert.That(async () => await HttpObject.ListS3Async(client, HttpListingFixture.Address, "*", pages, CancellationToken.None).ToArrayAsync())
            .Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(1);
    }

    /// <summary>Rejects a continuation cycle before asking the signer or server for another page.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task RepeatedTokenDoesNotOpenThirdPage()
    {
        var requests = 0;
        var signed = new List<string?>();
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty, "opaque%2Btoken");
        });
        const int pages = 10;
        await Assert.That(async () => await HttpObject.ListS3Async(client, Address, "*", pages, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        const int expected = 2;
        await Assert.That(requests).IsEqualTo(expected);
        await Assert.That(signed.Count).IsEqualTo(expected);
        await Assert.That(signed[0]).IsNull();
        await Assert.That(signed[1]).IsEqualTo("opaque%2Btoken");

        ValueTask<Uri> Address(string? continuation, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            signed.Add(continuation);
            return ValueTask.FromResult(HttpListingFixture.Bucket);
        }
    }

    /// <summary>Stops at the page bound before any extra resolver or HTTP call.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task MaximumPagesFailsBeforeExtraRequest()
    {
        var requests = 0;
        var signed = 0;
        using var client = HttpFixture.Client(_ =>
        {
            requests++;
            return HttpListingFixture.Page(string.Empty, "next");
        });
        await Assert.That(async () => await HttpObject.ListS3Async(client, Address, "*", 1, CancellationToken.None).ToArrayAsync()).Throws<InvalidDataException>();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(signed).IsEqualTo(1);

        ValueTask<Uri> Address(string? continuation, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            signed++;
            return HttpListingFixture.Address(continuation, token);
        }
    }
}
