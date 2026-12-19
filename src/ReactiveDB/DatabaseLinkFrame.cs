// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Bounded, versioned framing. This is an application protocol, not cryptography.</summary>
internal static class DatabaseLinkFrame
{
    /// <summary>Maximum request body bytes.</summary>
    internal const int MaximumRequestLength = 129;

    /// <summary>Maximum response bytes, including status.</summary>
    internal const int MaximumLength = 1_048_576;

    /// <summary>Validates the restricted operation identifier.</summary>
    /// <param name="name">Operation name.</param>
    /// <exception cref="ArgumentException">Invalid identifier.</exception>
    internal static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 128)
        {
            throw new ArgumentException("Operation name exceeds 128 characters.", nameof(name));
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '-'))
            {
                throw new ArgumentException("Operation name contains an invalid character.", nameof(name));
            }
        }
    }

    /// <summary>Writes a bounded frame.</summary>
    /// <param name="stream">Duplex stream.</param>
    /// <param name="payload">Body bytes.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Write completion.</returns>
    /// <exception cref="InvalidDataException">Invalid body length.</exception>
    internal static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (payload.Length is < 1 or > MaximumLength)
        {
            throw new InvalidDataException("Link frame size is out of range.");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length);
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads a frame, rejecting its length before allocating the payload.</summary>
    /// <param name="stream">Duplex stream.</param>
    /// <param name="limit">Maximum permitted body bytes.</param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Body bytes.</returns>
    /// <exception cref="InvalidDataException">Invalid body length.</exception>
    internal static async Task<byte[]> ReadAsync(Stream stream, int limit, CancellationToken cancellationToken)
    {
        var header = new byte[4];
        await stream.ReadExactlyAsync(header, cancellationToken).ConfigureAwait(false);
        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length < 1 || length > limit)
        {
            throw new InvalidDataException("Link frame size is out of range.");
        }

        var payload = new byte[length];
        await stream.ReadExactlyAsync(payload, cancellationToken).ConfigureAwait(false);
        return payload;
    }

    /// <summary>Encodes a protocol version and validated operation identifier.</summary>
    /// <param name="name">Operation name.</param>
    /// <returns>Versioned request.</returns>
    internal static byte[] Request(string name)
    {
        ValidateName(name);
        var request = new byte[name.Length + 1];
        request[0] = 1;
        _ = Encoding.ASCII.GetBytes(name, request.AsSpan(1));
        return request;
    }
}
