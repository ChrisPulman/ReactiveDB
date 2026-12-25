// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Web;

/// <summary>Creates the addresses of the pages of a bucket list, and stops at the limit.</summary>
/// <param name="bucket">Address of the bucket.</param>
/// <param name="start">Text with which every wanted key starts.</param>
internal sealed class BucketPages(Uri bucket, string start)
{
    /// <summary>Names in a page.</summary>
    internal const int PageSize = 1000;

    /// <summary>Address of the first page.</summary>
    private readonly string _first = $"{bucket.AbsoluteUri}?list-type=2&encoding-type=url&prefix={Uri.EscapeDataString(start)}";

    /// <summary>Requested pages.</summary>
    private int _count;

    /// <summary>Gets the address of the latest page.</summary>
    internal Uri Latest { get; private set; } = bucket;

    /// <summary>Gets a value indicating whether there are more pages than are read.</summary>
    internal bool IsLimited { get; private set; }

    /// <summary>Creates the address of the next page.</summary>
    /// <param name="next">Mark that the server gave with the latest page, or null for the first one.</param>
    /// <returns>The address.</returns>
    /// <exception cref="InvalidDataException">The limit is reached.</exception>
    internal Uri Next(string? next)
    {
        if (_count == BucketListing.MaximumPages)
        {
            IsLimited = true;
            throw new InvalidDataException("The limit of pages is reached.");
        }

        _count++;
        Latest = new(next is null ? _first : $"{_first}&continuation-token={Uri.EscapeDataString(next)}");
        return Latest;
    }
}
