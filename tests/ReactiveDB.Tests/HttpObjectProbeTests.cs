// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;

namespace ReactiveDB.Tests;

/// <summary>Checks validation of partial-content probe responses.</summary>
public sealed class HttpObjectProbeTests
{
    /// <summary>Maximum accepted object length.</summary>
    private const long MaximumBytes = 100;

    /// <summary>Probe content-range header name.</summary>
    private const string RangeHeader = "Content-Range";

    /// <summary>Entity tag header name.</summary>
    private const string TagHeader = "ETag";

    /// <summary>A valid probe content range.</summary>
    private const string ValidRange = "bytes 0-0/5";

    /// <summary>A valid strong entity tag.</summary>
    private const string StrongTag = "\"v1\"";

    /// <summary>Rejects missing or invalid content ranges on a partial probe.</summary>
    /// <param name="range">Content-Range header value, or null to omit it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("items 0-0/5")]
    [Arguments("bytes 1-1/5")]
    [Arguments("bytes 0-1/5")]
    [Arguments("bytes 0-0/*")]
    [Arguments("bytes */5")]
    [Arguments("bytes 0-0/0")]
    [Arguments("bytes 0-0/101")]
    public async Task InvalidContentRangeIsRejected(string? range)
    {
        using var client = HttpFixture.Client(_ => Response(range, StrongTag));
        await Assert.That(() => HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes))
            .Throws<InvalidDataException>();
    }

    /// <summary>Rejects missing, weak and wildcard validators on a partial probe.</summary>
    /// <param name="tag">ETag header value, or null to omit it.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(null)]
    [Arguments("W/\"v1\"")]
    [Arguments("*")]
    public async Task MissingOrWeakTagIsRejected(string? tag)
    {
        using var client = HttpFixture.Client(_ => Response(ValidRange, tag));
        await Assert.That(() => HttpObject.OpenAsync(client, HttpFixture.Address, MaximumBytes))
            .Throws<InvalidDataException>();
    }

    /// <summary>Creates a partial probe with explicitly controlled raw headers.</summary>
    /// <param name="range">Content-Range header value, or null to omit it.</param>
    /// <param name="tag">ETag header value, or null to omit it.</param>
    /// <returns>A partial-content response.</returns>
    private static HttpResponseMessage Response(string? range, string? tag)
    {
        var response = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent([1]) };
        if (range is not null)
        {
            _ = response.Content.Headers.TryAddWithoutValidation(RangeHeader, range);
        }

        if (tag is not null)
        {
            _ = response.Headers.TryAddWithoutValidation(TagHeader, tag);
        }

        return response;
    }
}
