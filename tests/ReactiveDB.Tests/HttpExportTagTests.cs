// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Checks upload response entity tags before publishing a manifest.</summary>
public sealed class HttpExportTagTests
{
    /// <summary>Maximum tag length including its quotation marks.</summary>
    private const int MaximumTagLength = 512;

    /// <summary>Number of quote characters surrounding an entity tag.</summary>
    private const int QuoteCount = 2;

    /// <summary>Requests in a completed publication.</summary>
    private const int PublicationRequests = 2;

    /// <summary>Entity tag header name.</summary>
    private const string ETagHeader = "ETag";

    /// <summary>Payload consumed during each test upload.</summary>
    private static readonly byte[] Data = [0x42];

    /// <summary>Rejects missing, weak, wildcard and non-ASCII data upload tags.</summary>
    /// <param name="tag">Value of the response ETag header, or null when absent.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("W/\"v1\"")]
    [Arguments("*")]
    [Arguments("\"é\"")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidUploadTag(string? tag) => AssertRejectedAsync(tag);

    /// <summary>Rejects a strong tag one byte over the maximum length.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task RejectsOversizedUploadTag()
    {
        var tag = $"\"{new string('a', MaximumTagLength - QuoteCount + 1)}\"";
        await AssertRejectedAsync(tag);
    }

    /// <summary>Accepts a strong ASCII tag exactly at the maximum and includes it in the manifest.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task AcceptsMaximumLengthUploadTag()
    {
        var tag = $"\"{new string('a', MaximumTagLength - QuoteCount)}\"";
        var requests = 0;
        var headerAdded = false;
        byte[]? manifest = null;
        using var handler = new HttpExportHandler((request, bytes) =>
        {
            requests++;
            if (requests == 1)
            {
                var response = HttpExportHandler.Created();
                _ = response.Headers.Remove(ETagHeader);
                headerAdded = response.Headers.TryAddWithoutValidation(ETagHeader, tag);
                return response;
            }

            manifest = bytes;
            return new HttpResponseMessage(HttpStatusCode.NoContent);
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Data);
        await HttpObject.PublishAsync(client, HttpExportHandler.Data, HttpExportHandler.Manifest, source, Data.Length, CancellationToken.None);
        await Assert.That(headerAdded).IsTrue();
        await Assert.That(requests).IsEqualTo(PublicationRequests);
        await Assert.That(manifest).IsNotNull();
        var encodedTag = Encoding.ASCII.GetBytes(tag);
        await Assert.That(encodedTag.Length).IsEqualTo(MaximumTagLength);
        var manifestBytes = manifest!;
        await Assert.That(System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            manifestBytes.AsSpan(manifestBytes.Length - encodedTag.Length),
            encodedTag)).IsTrue();
        await Assert.That(source.CanRead).IsTrue();
    }

    /// <summary>Checks that an invalid tag stops publication after consuming the data body.</summary>
    /// <param name="tag">Header value to use, or null when absent.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertRejectedAsync(string? tag)
    {
        var requests = 0;
        var headerAdded = true;
        using var handler = new HttpExportHandler((_, _) =>
        {
            requests++;
            var response = HttpExportHandler.Created();
            _ = response.Headers.Remove(ETagHeader);
            if (tag is not null)
            {
                headerAdded = response.Headers.TryAddWithoutValidation(ETagHeader, tag);
            }

            return response;
        });
        using var client = HttpFixture.Client(handler);
        await using var source = new MemoryStream(Data);
        await Assert.That(async () => await HttpObject.PublishAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            source,
            Data.Length,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(headerAdded).IsTrue();
        await Assert.That(requests).IsEqualTo(1);
        await Assert.That(source.Position).IsEqualTo((long)Data.Length);
        await Assert.That(source.CanRead).IsTrue();
    }
}
