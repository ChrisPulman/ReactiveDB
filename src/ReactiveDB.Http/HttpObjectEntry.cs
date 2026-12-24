// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes one immutable representation observed during an object listing.</summary>
[System.Diagnostics.DebuggerDisplay("{Length} bytes")]
public sealed class HttpObjectEntry
{
    /// <summary>Transport shared with the listing.</summary>
    private readonly HttpClient _client;

    /// <summary>Initializes a new instance of the <see cref="HttpObjectEntry"/> class.</summary>
    /// <param name="client">Trusted transport.</param>
    /// <param name="key">Decoded key.</param>
    /// <param name="length">Byte count.</param>
    /// <param name="tag">Strong entity tag.</param>
    internal HttpObjectEntry(HttpClient client, string key, long length, string tag)
    {
        _client = client;
        Key = key;
        Length = length;
        ETag = tag;
    }

    /// <summary>Gets the object key without interpreting it as a path or address.</summary>
    public string Key { get; }

    /// <summary>Gets the object length in bytes.</summary>
    public long Length { get; }

    /// <summary>Gets the quoted strong entity tag.</summary>
    public string ETag { get; }

    /// <summary>Opens a separately authorized location, requiring the listed tag and length.</summary>
    /// <param name="address">Host-supplied trusted URL corresponding to this key.</param>
    /// <param name="maxBytes">Positive maximum object length.</param>
    /// <param name="cancellationToken">Caller cancellation.</param>
    /// <returns>Validated object.</returns>
    /// <exception cref="InvalidDataException">The listed object exceeds the budget or no longer matches.</exception>
    public Task<HttpObject> OpenAsync(Uri address, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBytes);
        if (Length > maxBytes)
        {
            throw new InvalidDataException("Listed object exceeds the configured limit.");
        }

        return HttpObject.OpenVersionAsync(_client, address, Length, new(ETag), cancellationToken);
    }
}
