// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB;

/// <summary>Encodes and validates bounded completion markers.</summary>
public sealed partial class HttpObject
{
    /// <summary>Maximum length of a quoted strong entity tag.</summary>
    private const int MaximumTagBytes = 512;

    /// <summary>Offset of the location fingerprint.</summary>
    private const int LocationOffset = sizeof(long) + sizeof(long);

    /// <summary>Offset of the trailing validator.</summary>
    private const int TagOffset = LocationOffset + SHA256.HashSizeInBytes;

    /// <summary>Gets the marker format identifier.</summary>
    private static ReadOnlySpan<byte> Magic => "RDBEX01\n"u8;

    /// <summary>Builds a marker without persisting the address or query credentials.</summary>
    /// <param name="dataAddress">Data location.</param>
    /// <param name="length">Exact representation length.</param>
    /// <param name="tag">Validator returned by the data upload.</param>
    /// <returns>Binary completion marker.</returns>
    /// <exception cref="InvalidDataException">Unsupported validator.</exception>
    internal static byte[] CreateManifest(Uri dataAddress, long length, EntityTagHeaderValue tag)
    {
        if (tag.IsWeak || tag.Tag.Length > MaximumTagBytes || !IsStrongTag(tag.Tag))
        {
            throw new InvalidDataException(Failure);
        }

        var bytes = new byte[TagOffset + tag.Tag.Length];
        Magic.CopyTo(bytes);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(Magic.Length), length);
        _ = SHA256.HashData(Encoding.UTF8.GetBytes(dataAddress.GetLeftPart(UriPartial.Path)), bytes.AsSpan(LocationOffset));
        _ = Encoding.ASCII.GetBytes(tag.Tag, bytes.AsSpan(TagOffset));
        return bytes;
    }

    /// <summary>Fetches a bounded whole metadata response.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="address">Marker location.</param>
    /// <param name="limit">Maximum accepted bytes.</param>
    /// <param name="token">Caller cancellation.</param>
    /// <returns>Bounded marker bytes.</returns>
    /// <exception cref="InvalidDataException">The marker is missing or malformed.</exception>
    private static async Task<byte[]> FetchMetadataAsync(HttpClient client, Uri address, int limit, CancellationToken token)
    {
        using var deadline = Deadline(token);
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        request.Headers.AcceptEncoding.Add(new("identity"));
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false);
        if (response.StatusCode != HttpStatusCode.OK || response.Content.Headers.Contains("Content-Range"))
        {
            throw new InvalidDataException(Failure);
        }

        ValidateEncoding(response.Content);
        return await BufferAsync(response.Content, limit, deadline.Token).ConfigureAwait(false);
    }

    /// <summary>Checks object identity before issuing the data request.</summary>
    /// <param name="address">Expected location.</param>
    /// <param name="bytes">Bounded marker.</param>
    /// <param name="limit">Maximum data length.</param>
    /// <returns>The committed byte count and validator.</returns>
    /// <exception cref="InvalidDataException">Invalid publication.</exception>
    private static (long Length, EntityTagHeaderValue Tag) ParseManifest(Uri address, ReadOnlySpan<byte> bytes, long limit)
    {
        if (bytes.Length < TagOffset || !bytes.StartsWith(Magic))
        {
            throw new InvalidDataException(Failure);
        }

        var length = BinaryPrimitives.ReadInt64LittleEndian(bytes[Magic.Length..]);
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(Encoding.UTF8.GetBytes(address.GetLeftPart(UriPartial.Path)), hash);
        if (length < 0 || length > limit || !CryptographicOperations.FixedTimeEquals(hash, bytes[LocationOffset..TagOffset]))
        {
            throw new InvalidDataException(Failure);
        }

        var tag = Encoding.Latin1.GetString(bytes[TagOffset..]);
        if (!IsStrongTag(tag))
        {
            throw new InvalidDataException(Failure);
        }

        return (length, new(tag));
    }

    /// <summary>Requires a complete quoted ASCII validator without controls or embedded quotes.</summary>
    /// <param name="value">Validator text.</param>
    /// <returns>Whether the value can be used as a strong validator.</returns>
    private static bool IsStrongTag(string value)
    {
        const int quotes = 2;
        return value.Length >= quotes && value[0] == '"' && value[^1] == '"'
            && !value.AsSpan(1, value.Length - quotes).ContainsAnyExceptInRange('!', '~')
            && !value.AsSpan(1, value.Length - quotes).Contains('"');
    }
}
