// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Security;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Creates deterministic object-listing responses for HTTP tests.</summary>
internal static class HttpListingFixture
{
    /// <summary>Gets the trusted bucket address used by listing tests.</summary>
    internal static Uri Bucket { get; } = new("https://example.invalid/bucket");

    /// <summary>Returns the fixture address for any continuation token.</summary>
    /// <param name="continuation">Opaque continuation token, or null for the first page.</param>
    /// <param name="token">Listing cancellation.</param>
    /// <returns>The fixture address.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<Uri> Address(string? continuation, CancellationToken token)
    {
        _ = continuation;
        token.ThrowIfCancellationRequested();
        return ValueTask.FromResult(Bucket);
    }

    /// <summary>Creates one listing page with the supplied raw entry elements.</summary>
    /// <param name="entries">Raw XML contents elements.</param>
    /// <param name="next">Next opaque token, or null for a final page.</param>
    /// <returns>A successful HTTP response containing the listing page.</returns>
    internal static HttpResponseMessage Page(string entries, string? next = null)
    {
        var continuation = next is null ? string.Empty : $"<NextContinuationToken>{SecurityElement.Escape(next)}</NextContinuationToken>";
        var truncated = next is null ? "false" : "true";
        var xml = $"<ListBucketResult>{entries}<IsTruncated>{truncated}</IsTruncated>{continuation}</ListBucketResult>";
        return HttpFixture.Full(Encoding.UTF8.GetBytes(xml));
    }

    /// <summary>Creates a listing entry with an escaped key and strong entity tag.</summary>
    /// <param name="key">Literal object key.</param>
    /// <param name="length">Object length in bytes.</param>
    /// <returns>A contents element.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static string Entry(string key, long length = 3) => string.Create(
        CultureInfo.InvariantCulture,
        $"<Contents><Key>{SecurityElement.Escape(key)}</Key><Size>{length}</Size><ETag>&quot;v1&quot;</ETag></Contents>");
}
