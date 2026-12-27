// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB.UI.Data.Links;

/// <summary>
/// Reads requests and writes answers of a database link, as docs/SecureDatabaseLinks.md describes them: a length of four bytes with the
/// highest first, then a version and a name, or a status and data.
/// </summary>
internal static class LinkProtocol
{
    /// <summary>Reserved query that lists the operations of a server.</summary>
    internal const string ListOperation = "reactivedb.operations";

    /// <summary>Reserved operation that upgrades an authenticated connection to subscriptions.</summary>
    internal const string SubscribeOperation = "reactivedb.subscribe";

    /// <summary>Start of the names that only the application can offer.</summary>
    internal const string ReservedPrefix = "reactivedb.";

    /// <summary>Largest number of data bytes in one answer. One more byte holds the status.</summary>
    internal const int MaximumAnswer = 1_048_575;

    /// <summary>Largest request: a version and the longest name.</summary>
    private const int MaximumRequest = 129;

    /// <summary>Version of the protocol.</summary>
    private const byte Version = 1;

    /// <summary>Bytes of the length.</summary>
    private const int LengthSize = 4;

    /// <summary>Status of a successful operation.</summary>
    private const byte Success = 0;

    /// <summary>Status of an operation that the client may not run.</summary>
    private const byte Denied = 1;

    /// <summary>Waits for the next request.</summary>
    /// <param name="stream">Encrypted connection.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The requested name, or null when the client has closed the connection.</returns>
    /// <exception cref="InvalidDataException">The client does not follow the protocol.</exception>
    internal static async Task<string?> ReadAsync(Stream stream, CancellationToken cancellationToken)
    {
        var header = new byte[LengthSize];
        var received = await stream.ReadAtLeastAsync(header, LengthSize, false, cancellationToken).ConfigureAwait(false);
        if (received == 0)
        {
            return null;
        }

        var length = received < LengthSize ? 0 : BinaryPrimitives.ReadInt32BigEndian(header);
        if (length is <= 1 or > MaximumRequest)
        {
            throw Malformed();
        }

        var request = new byte[length];
        await stream.ReadExactlyAsync(request, cancellationToken).ConfigureAwait(false);
        if (request[0] != Version)
        {
            throw Malformed();
        }

        var name = Encoding.ASCII.GetString(request, 1, length - 1);
        return LinkNames.IsValid(name) ? name : throw Malformed();
    }

    /// <summary>Answers a successful operation.</summary>
    /// <param name="stream">Encrypted connection.</param>
    /// <param name="data">JSON rows, or the number of changed rows.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of the answer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task AnswerAsync(Stream stream, ReadOnlyMemory<byte> data, CancellationToken cancellationToken) => WriteAsync(stream, Success, data, cancellationToken);

    /// <summary>Refuses an operation without a reason, because the client must not learn whether it exists.</summary>
    /// <param name="stream">Encrypted connection.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of the answer.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task DenyAsync(Stream stream, CancellationToken cancellationToken) => WriteAsync(stream, Denied, ReadOnlyMemory<byte>.Empty, cancellationToken);

    /// <summary>Writes one answer.</summary>
    /// <param name="stream">Encrypted connection.</param>
    /// <param name="status">Outcome.</param>
    /// <param name="data">Data.</param>
    /// <param name="cancellationToken">Stops writing.</param>
    /// <returns>Completion of the answer.</returns>
    private static async Task WriteAsync(Stream stream, byte status, ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        var header = new byte[LengthSize + 1];
        BinaryPrimitives.WriteInt32BigEndian(header, data.Length + 1);
        header[LengthSize] = status;
        await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await stream.WriteAsync(data, cancellationToken).ConfigureAwait(false);
        await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the error for a request that does not follow the protocol.</summary>
    /// <returns>The error.</returns>
    private static InvalidDataException Malformed() => new("The program at the other end does not speak the protocol of ReactiveDB database links.");
}
