// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace ReactiveDB;

/// <summary>Framing on an authenticated connection after selecting reactive mode in V1.</summary>
internal static class DatabaseLinkWire
{
    /// <summary>Maximum encoded data in one message.</summary>
    internal const int MaximumPayloadLength = DatabaseLinkFrame.MaximumLength - Header;

    /// <summary>Byte offset of the snapshot version.</summary>
    private const int VersionOffset = 1 + sizeof(int);

    /// <summary>Kind, correlation identifier and snapshot version in network order.</summary>
    private const int Header = 13;

    /// <summary>Writes a complete message while the caller holds the stream's writer gate.</summary>
    /// <param name="stream">Authenticated transport.</param>
    /// <param name="kind">Message type.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="version">Snapshot version or zero.</param>
    /// <param name="payload">Encoded message body.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>Write completion.</returns>
    /// <exception cref="InvalidDataException">Payload exceeds the message limit.</exception>
    internal static Task WriteAsync(Stream stream, DatabaseLinkKind kind, int id, long version, ReadOnlyMemory<byte> payload, CancellationToken cancellationToken)
    {
        if (payload.Length > MaximumPayloadLength)
        {
            throw new InvalidDataException("Link message exceeds the frame limit.");
        }

        var frame = new byte[Header + payload.Length];
        frame[0] = (byte)kind;
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1), id);
        BinaryPrimitives.WriteInt64BigEndian(frame.AsSpan(VersionOffset), version);
        payload.Span.CopyTo(frame.AsSpan(Header));
        return DatabaseLinkFrame.WriteAsync(stream, frame, cancellationToken);
    }

    /// <summary>Validates direction, correlation, version and payload before dispatch.</summary>
    /// <param name="stream">Authenticated transport.</param>
    /// <param name="request">True for client requests.</param>
    /// <param name="cancellationToken">Session cancellation.</param>
    /// <returns>A validated message.</returns>
    /// <exception cref="InvalidDataException">Malformed message.</exception>
    internal static async Task<DatabaseLinkMessage> ReadAsync(Stream stream, bool request, CancellationToken cancellationToken)
    {
        var frame = await DatabaseLinkFrame.ReadAsync(stream, request ? Header + DatabaseLinkFrame.MaximumRequestLength - 1 : DatabaseLinkFrame.MaximumLength, cancellationToken).ConfigureAwait(false);
        if (frame.Length < Header)
        {
            throw new InvalidDataException("Incomplete link header.");
        }

        var kind = (DatabaseLinkKind)frame[0];
        var id = BinaryPrimitives.ReadInt32BigEndian(frame.AsSpan(1));
        var version = BinaryPrimitives.ReadInt64BigEndian(frame.AsSpan(VersionOffset));
        var validDirection = request
            ? kind is >= DatabaseLinkKind.Subscribe and <= DatabaseLinkKind.Ping
            : kind is >= DatabaseLinkKind.Result and <= DatabaseLinkKind.Pong;
        if (!validDirection || !ValidHeader(kind, id, version, frame.Length > Header))
        {
            throw new InvalidDataException("Invalid link message.");
        }

        if (kind is DatabaseLinkKind.Subscribe or DatabaseLinkKind.Execute)
        {
            try
            {
                DatabaseLinkFrame.ValidateName(Encoding.ASCII.GetString(frame, Header, frame.Length - Header));
            }
            catch (ArgumentException error)
            {
                throw new InvalidDataException("Invalid link operation.", error);
            }
        }

        return new(kind, id, version, frame[Header..]);
    }

    /// <summary>Checks the identifier, version and payload for the given message type.</summary>
    /// <param name="kind">Message type.</param>
    /// <param name="id">Correlation identifier.</param>
    /// <param name="version">Snapshot version.</param>
    /// <param name="hasData">Whether a payload was supplied.</param>
    /// <returns>True for a valid combination.</returns>
    private static bool ValidHeader(DatabaseLinkKind kind, int id, long version, bool hasData)
    {
        var heartbeat = kind is DatabaseLinkKind.Ping or DatabaseLinkKind.Pong;
        var observation = kind is DatabaseLinkKind.Snapshot or DatabaseLinkKind.Update;
        var requiresData = observation || kind is DatabaseLinkKind.Subscribe or DatabaseLinkKind.Execute or DatabaseLinkKind.Result;
        return (heartbeat ? id == 0 : id > 0)
            && (observation ? version >= 0 : version == 0)
            && requiresData == hasData;
    }
}
