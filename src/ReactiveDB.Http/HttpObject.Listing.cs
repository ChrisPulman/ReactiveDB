// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Lists objects through bounded ListObjectsV2 pages.</summary>
public sealed partial class HttpObject
{
    /// <summary>Maximum accepted bytes in one listing page.</summary>
    private const int PageBytes = 4 * 1024 * 1024;

    /// <summary>Lists keys in a trusted, unsigned bucket endpoint without a delimiter.</summary>
    /// <param name="bucketAddress">Query-free bucket URI.</param>
    /// <param name="prefix">Literal server-side prefix.</param>
    /// <param name="pattern">Case-sensitive glob over the entire decoded key.</param>
    /// <param name="maxPages">Maximum requests, from one through 10,000.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Matching entries in response order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<HttpObjectEntry> ListS3Async(Uri bucketAddress, string prefix, string pattern, int maxPages, CancellationToken cancellationToken) =>
        ListS3Async(Transport, bucketAddress, prefix, pattern, maxPages, cancellationToken);

    /// <summary>Lists keys using a scoped address provider for each page.</summary>
    /// <param name="pageAddress">Resolves a complete trusted page URI from the opaque token, initially null.</param>
    /// <param name="pattern">Case-sensitive glob over the complete key.</param>
    /// <param name="maxPages">Maximum requests, from one through 10,000.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Matching entries in response order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static IAsyncEnumerable<HttpObjectEntry> ListS3Async(Func<string?, CancellationToken, ValueTask<Uri>> pageAddress, string pattern, int maxPages, CancellationToken cancellationToken) =>
        ListS3Async(Transport, pageAddress, pattern, maxPages, cancellationToken);

    /// <summary>Builds the unsigned listing query without interpolating unescaped keys.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="bucketAddress">Bucket address.</param>
    /// <param name="prefix">Literal prefix.</param>
    /// <param name="pattern">Key glob.</param>
    /// <param name="maxPages">Request budget.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Matching entries.</returns>
    /// <exception cref="ArgumentException">Invalid bucket URI or prefix.</exception>
    internal static IAsyncEnumerable<HttpObjectEntry> ListS3Async(HttpClient client, Uri bucketAddress, string prefix, string pattern, int maxPages, CancellationToken cancellationToken)
    {
        var bucket = ValidateAddress(bucketAddress);
        ArgumentNullException.ThrowIfNull(prefix);
        if (bucket.Query.Length != 0 || StrictKeyUtf8.GetByteCount(prefix) > MaximumKeyBytes)
        {
            throw new ArgumentException("Expected a query-free bucket URL and a prefix of at most 1024 UTF-8 bytes.");
        }

        var start = $"{bucket.AbsoluteUri}?list-type=2&encoding-type=url&prefix={Uri.EscapeDataString(prefix)}";
        return ListS3Async(
            client,
            (next, _) => ValueTask.FromResult(new Uri(next is null ? start : $"{start}&continuation-token={Uri.EscapeDataString(next)}")),
            pattern,
            maxPages,
            cancellationToken);
    }

    /// <summary>Follows opaque continuation tokens, releasing each response before yielding.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="pageAddress">Page resolver.</param>
    /// <param name="pattern">Key glob.</param>
    /// <param name="maxPages">Page budget.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Matching entries.</returns>
    /// <exception cref="InvalidDataException">A page failed validation or exceeded its budget.</exception>
    /// <exception cref="ArgumentException">Invalid glob.</exception>
    internal static async IAsyncEnumerable<HttpObjectEntry> ListS3Async(
        HttpClient client,
        Func<string?, CancellationToken, ValueTask<Uri>> pageAddress,
        string pattern,
        int maxPages,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        const int pageLimit = 10_000;
        const int patternLimit = 4096;
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(pageAddress);
        ArgumentException.ThrowIfNullOrEmpty(pattern);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPages);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxPages, pageLimit);
        if (pattern.Length > patternLimit)
        {
            throw new ArgumentException("Invalid key pattern.", nameof(pattern));
        }

        _ = StrictKeyUtf8.GetByteCount(pattern);
        HashSet<string>? visited = null;
        string? next = null;
        do
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (maxPages == 0)
            {
                throw new InvalidDataException(Failure);
            }

            maxPages--;
            var page = await ReadPageAsync(client, pageAddress, next, cancellationToken).ConfigureAwait(false);
            next = page.Next;
            if (next is not null && !(visited ??= []).Add(next))
            {
                throw new InvalidDataException(Failure);
            }

            foreach (var entry in page.Entries)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (SqlGlob.Match(entry.Key, pattern, cancellationToken))
                {
                    yield return entry;
                }
            }
        }
        while (next is not null);
    }

    /// <summary>Resolves and validates a single page without exposing URL or response details.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="resolver">Page resolver.</param>
    /// <param name="next">Opaque continuation token.</param>
    /// <param name="token">Caller cancellation.</param>
    /// <returns>Verified page.</returns>
    /// <exception cref="InvalidDataException">The page could not be resolved or parsed.</exception>
    private static async Task<ListingPage> ReadPageAsync(HttpClient client, Func<string?, CancellationToken, ValueTask<Uri>> resolver, string? next, CancellationToken token)
    {
        using var deadline = Deadline(token);
        try
        {
            var address = await resolver(next, deadline.Token).AsTask().WaitAsync(deadline.Token).ConfigureAwait(false);
            _ = ValidateAddress(address);
            deadline.Token.ThrowIfCancellationRequested();
            var bytes = await FetchMetadataAsync(client, address, PageBytes, deadline.Token).ConfigureAwait(false);
            return ParseListing(client, bytes, deadline.Token);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            token.ThrowIfCancellationRequested();
            throw new InvalidDataException(Failure);
        }
    }
}
