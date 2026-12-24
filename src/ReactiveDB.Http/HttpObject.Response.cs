// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Http.Headers;

namespace ReactiveDB;

/// <summary>Validates remote representations.</summary>
public sealed partial class HttpObject
{
    /// <summary>Checks the first response before exposing the representation.</summary>
    /// <param name="client">Transport.</param>
    /// <param name="address">Trusted address.</param>
    /// <param name="response">Probe response.</param>
    /// <param name="limit">Maximum object size.</param>
    /// <param name="token">Request deadline.</param>
    /// <returns>Validated object.</returns>
    /// <exception cref="InvalidDataException">Invalid probe.</exception>
    private static async Task<HttpObject> InspectAsync(HttpClient client, Uri address, HttpResponseMessage response, long limit, CancellationToken token)
    {
        var content = response.Content;
        var range = content.Headers.ContentRange;
        if (IsEmpty(response.StatusCode, range))
        {
            return new(client, address, 0, null, []);
        }

        if (response.StatusCode == HttpStatusCode.OK && !content.Headers.Contains("Content-Range"))
        {
            ValidateEncoding(content);
            var bytes = await BufferAsync(content, (int)Math.Min(limit, BufferLimit), token).ConfigureAwait(false);
            return new(client, address, bytes.Length, null, bytes);
        }

        if (range?.Length is not long length || length <= 0 || length > limit || response.Headers.ETag is not { IsWeak: false } tag || tag.Tag == "*")
        {
            throw new InvalidDataException(Failure);
        }

        ValidateRange(response, 0, 1, length, tag);
        await ReadBodyAsync(content, new byte[1], token).ConfigureAwait(false);
        return new(client, address, length, tag, null);
    }

    /// <summary>Checks the representation and exact requested interval.</summary>
    /// <param name="response">Response to validate.</param>
    /// <param name="offset">First byte.</param>
    /// <param name="count">Requested bytes.</param>
    /// <param name="length">Original length.</param>
    /// <param name="tag">Original strong validator.</param>
    /// <exception cref="InvalidDataException">The server did not return the requested version and range.</exception>
    private static void ValidateRange(HttpResponseMessage response, long offset, int count, long length, EntityTagHeaderValue tag)
    {
        var range = response.Content.Headers.ContentRange;
        if (response.StatusCode != HttpStatusCode.PartialContent || !tag.Equals(response.Headers.ETag)
            || range is null || !IsBytes(range) || range.From != offset || range.To != offset + count - 1 || range.Length != length)
        {
            throw new InvalidDataException(Failure);
        }

        ValidateEncoding(response.Content);
    }

    /// <summary>Recognizes an empty representation.</summary>
    /// <param name="status">Response status.</param>
    /// <param name="range">Unsatisfied range.</param>
    /// <returns>Whether the server explicitly reports zero bytes.</returns>
    private static bool IsEmpty(HttpStatusCode status, ContentRangeHeaderValue? range) =>
        status == HttpStatusCode.RequestedRangeNotSatisfiable && range is { HasRange: false, Length: 0 } && IsBytes(range);

    /// <summary>Checks the range unit.</summary>
    /// <param name="range">Parsed content range.</param>
    /// <returns>Whether the response measures bytes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsBytes(ContentRangeHeaderValue range) => string.Equals(range.Unit, "bytes", StringComparison.OrdinalIgnoreCase);

    /// <summary>Rejects transformed bodies.</summary>
    /// <param name="content">Response content.</param>
    /// <exception cref="InvalidDataException">Unexpected encoding.</exception>
    private static void ValidateEncoding(HttpContent content)
    {
        foreach (var encoding in content.Headers.ContentEncoding)
        {
            if (!string.Equals(encoding, "identity", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(Failure);
            }
        }
    }

    /// <summary>Checks framing and reads exactly one body.</summary>
    /// <param name="content">Response content.</param>
    /// <param name="target">Exact expected length.</param>
    /// <param name="token">Request deadline.</param>
    /// <returns>Body completion.</returns>
    /// <exception cref="InvalidDataException">The response length is inconsistent.</exception>
    private static async Task ReadBodyAsync(HttpContent content, Memory<byte> target, CancellationToken token)
    {
        if (content.Headers.ContentLength is long length && length != target.Length)
        {
            throw new InvalidDataException(Failure);
        }

        var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await stream.ReadExactlyAsync(target, token).ConfigureAwait(false);
        if (await stream.ReadAsync(new byte[1], token).ConfigureAwait(false) != 0)
        {
            throw new InvalidDataException(Failure);
        }
    }

    /// <summary>Bounds full responses even with chunked transfer encoding.</summary>
    /// <param name="content">Response body.</param>
    /// <param name="limit">Maximum fallback size.</param>
    /// <param name="token">Request deadline.</param>
    /// <returns>Materialized bytes.</returns>
    /// <exception cref="InvalidDataException">The object exceeds the budget.</exception>
    private static async Task<byte[]> BufferAsync(HttpContent content, int limit, CancellationToken token)
    {
        if (content.Headers.ContentLength is long length)
        {
            if (length > limit)
            {
                throw new InvalidDataException(Failure);
            }

            var bytes = GC.AllocateUninitializedArray<byte>((int)length);
            await ReadBodyAsync(content, bytes, token).ConfigureAwait(false);
            return bytes;
        }

        const int growthFactor = 2;
        const int initialSize = 8192;
        var stream = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[Math.Min(limit + 1, initialSize)];
        var used = 0;
        while (used <= limit)
        {
            if (used == buffer.Length)
            {
                Array.Resize(ref buffer, Math.Min(limit + 1, used * growthFactor));
            }

            var read = await stream.ReadAsync(buffer.AsMemory(used), token).ConfigureAwait(false);
            if (read == 0)
            {
                Array.Resize(ref buffer, used);
                return buffer;
            }

            used += read;
        }

        throw new InvalidDataException(Failure);
    }
}
