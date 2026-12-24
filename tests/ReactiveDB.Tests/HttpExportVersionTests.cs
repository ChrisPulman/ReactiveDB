// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB.Tests;

/// <summary>Checks that opening a published object preserves its committed version and length.</summary>
public sealed class HttpExportVersionTests
{
    /// <summary>Committed data length.</summary>
    private const int DataLength = 4;

    /// <summary>Maximum accepted data length.</summary>
    private const int MaximumLength = 64;

    /// <summary>Short complete response body length.</summary>
    private const int ShortLength = 3;

    /// <summary>Long complete response body length.</summary>
    private const int LongLength = 5;

    /// <summary>Committed quoted entity tag.</summary>
    private const string Tag = "\"v1\"";

    /// <summary>Missing, weak and changed tags fail for both partial and complete data probes.</summary>
    /// <param name="kind">Invalid entity-tag variant.</param>
    /// <param name="partial">Whether the server returns partial content.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("missing", true)]
    [Arguments("weak", true)]
    [Arguments("changed", true)]
    [Arguments("missing", false)]
    [Arguments("weak", false)]
    [Arguments("changed", false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MismatchedDataTagIsRejected(string kind, bool partial) =>
        CheckRejectedAsync(() =>
        {
            var response = partial ? HttpFixture.Partial(0, DataLength, [0]) : HttpFixture.Full(new byte[DataLength]);
            response.Headers.ETag = kind switch
            {
                "missing" => null,
                "weak" => new EntityTagHeaderValue(Tag, isWeak: true),
                _ => new EntityTagHeaderValue("\"v2\""),
            };
            return response;
        });

    /// <summary>A failed conditional request cannot be opened as the committed representation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PreconditionFailureIsRejected() =>
        CheckRejectedAsync(static () => new HttpResponseMessage(HttpStatusCode.PreconditionFailed));

    /// <summary>A partial probe with a different total cannot match the committed length.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedRangeTotalIsRejected() =>
        CheckRejectedAsync(static () => HttpFixture.Partial(0, DataLength + 1, [0]));

    /// <summary>Complete responses must contain exactly the committed length, regardless of their Content-Length header.</summary>
    /// <param name="bodyLength">Actual response body length.</param>
    /// <param name="claimedLength">Whether the header falsely claims the committed length.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(ShortLength, false)]
    [Arguments(LongLength, false)]
    [Arguments(ShortLength, true)]
    [Arguments(LongLength, true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedFullBodyLengthIsRejected(int bodyLength, bool claimedLength) =>
        CheckRejectedAsync(() =>
        {
            var response = HttpFixture.Full(new byte[bodyLength]);
            response.Headers.ETag = new(Tag);
            if (claimedLength)
            {
                response.Content.Headers.ContentLength = DataLength;
            }

            return response;
        });

    /// <summary>Feeds a valid manifest followed by an invalid data response and verifies a sanitized rejection.</summary>
    /// <param name="dataResponse">Factory for the data probe response.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckRejectedAsync(Func<HttpResponseMessage> dataResponse)
    {
        var requests = new List<(string? Range, string Match)>();
        var manifest = HttpObject.CreateManifest(HttpExportHandler.Data, DataLength, new(Tag));
        using var handler = new HttpExportHandler((request, _) =>
        {
            if (request.RequestUri == HttpExportHandler.Manifest)
            {
                return HttpFixture.Full(manifest);
            }

            requests.Add((request.Headers.Range?.ToString(), request.Headers.IfMatch.ToString()));
            return dataResponse();
        });
        using var client = HttpFixture.Client(handler);
        var failure = await Assert.That(async () => await HttpObject.OpenPublishedAsync(
            client,
            HttpExportHandler.Data,
            HttpExportHandler.Manifest,
            MaximumLength,
            CancellationToken.None)).Throws<InvalidDataException>();
        await Assert.That(failure).IsNotNull();
        await Assert.That(failure!.InnerException).IsNull();
        await Assert.That(failure.Message.Contains("secretData", StringComparison.Ordinal)).IsFalse();
        await Assert.That(failure.Message.Contains("secretManifest", StringComparison.Ordinal)).IsFalse();
        await Assert.That(requests.Count).IsEqualTo(1);
        await Assert.That(requests[0]).IsEqualTo(("bytes=0-0", Tag));
    }
}
