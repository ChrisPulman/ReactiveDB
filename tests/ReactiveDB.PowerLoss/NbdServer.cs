// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB.PowerLoss;

/// <summary>A minimal fixed-newstyle NBD server that serves named <see cref="BlockOverlay"/> exports to QEMU on loopback.</summary>
/// <remarks>
/// Requests on a connection are processed and answered strictly in receive order, so a flush reply covers every write received before it.
/// Only simple replies are used; structured replies, extended headers, and metadata contexts are declined.
/// </remarks>
internal sealed class NbdServer : IAsyncDisposable
{
    /// <summary>The NBDMAGIC handshake value.</summary>
    private const ulong InitialMagic = 0x4e42444d41474943;

    /// <summary>The IHAVEOPT option magic.</summary>
    private const ulong OptionMagic = 0x49484156454F5054;

    /// <summary>Option reply magic.</summary>
    private const ulong ReplyMagic = 0x3e889045565a9;

    /// <summary>Request magic.</summary>
    private const uint RequestMagic = 0x25609513;

    /// <summary>Simple reply magic.</summary>
    private const uint SimpleReplyMagic = 0x67446698;

    /// <summary>NBD_FLAG_FIXED_NEWSTYLE | NBD_FLAG_NO_ZEROES.</summary>
    private const ushort HandshakeFlags = 0x3;

    /// <summary>Client NBD_FLAG_C_NO_ZEROES.</summary>
    private const uint ClientNoZeroes = 0x2;

    /// <summary>HAS_FLAGS | SEND_FLUSH | SEND_FUA | SEND_TRIM.</summary>
    private const ushort TransmissionFlags = 0x1 | 0x4 | 0x8 | 0x20;

    /// <summary>The NBD_OPT_EXPORT_NAME option.</summary>
    private const uint ExportNameOption = 1;

    /// <summary>The NBD_OPT_ABORT option.</summary>
    private const uint AbortOption = 2;

    /// <summary>The NBD_OPT_INFO option.</summary>
    private const uint InfoOption = 6;

    /// <summary>The NBD_OPT_GO option.</summary>
    private const uint GoOption = 7;

    /// <summary>The NBD_REP_ACK reply.</summary>
    private const uint AckReply = 1;

    /// <summary>The NBD_REP_INFO reply.</summary>
    private const uint InfoReply = 3;

    /// <summary>The NBD_REP_ERR_UNSUP reply.</summary>
    private const uint UnsupportedReply = 0x80000001;

    /// <summary>The NBD_REP_ERR_UNKNOWN reply.</summary>
    private const uint UnknownReply = 0x80000006;

    /// <summary>The NBD_INFO_EXPORT item.</summary>
    private const ushort ExportInfo = 0;

    /// <summary>The NBD_INFO_BLOCK_SIZE item.</summary>
    private const ushort BlockSizeInfo = 3;

    /// <summary>The NBD_CMD_READ command.</summary>
    private const ushort ReadCommand = 0;

    /// <summary>The NBD_CMD_WRITE command.</summary>
    private const ushort WriteCommand = 1;

    /// <summary>The NBD_CMD_DISC command.</summary>
    private const ushort DisconnectCommand = 2;

    /// <summary>The NBD_CMD_FLUSH command.</summary>
    private const ushort FlushCommand = 3;

    /// <summary>The NBD_CMD_TRIM command.</summary>
    private const ushort TrimCommand = 4;

    /// <summary>The NBD_CMD_FLAG_FUA flag.</summary>
    private const ushort FuaFlag = 0x1;

    /// <summary>EINVAL reply.</summary>
    private const uint InvalidError = 22;

    /// <summary>Preferred block size.</summary>
    private const uint PreferredBlock = 4096;

    /// <summary>Maximum request payload.</summary>
    private const uint MaximumPayload = 32 * 1024 * 1024;

    /// <summary>Bytes in a request header.</summary>
    private const int RequestHeaderSize = LengthField + Word;

    /// <summary>Zero padding after a legacy export-name reply.</summary>
    private const int LegacyPadding = 124;

    /// <summary>Bytes in a 16-bit field.</summary>
    private const int Short = sizeof(ushort);

    /// <summary>Bytes in a 32-bit field.</summary>
    private const int Word = sizeof(uint);

    /// <summary>Bytes in a 64-bit field.</summary>
    private const int Long = sizeof(ulong);

    /// <summary>Bytes in an option header or option reply prefix: magic and option.</summary>
    private const int OptionPrefix = Long + Word;

    /// <summary>Bytes in an option header: magic, option and length.</summary>
    private const int OptionHeaderSize = OptionPrefix + Word;

    /// <summary>Bytes in an option reply header: magic, option, type and length.</summary>
    private const int ReplyHeaderSize = OptionHeaderSize + Word;

    /// <summary>Bytes in an export-name reply before padding: size and flags.</summary>
    private const int ExportReplySize = Long + Short;

    /// <summary>Bytes in NBD_INFO_EXPORT: type, size and flags.</summary>
    private const int ExportInfoSize = Short + ExportReplySize;

    /// <summary>Bytes in NBD_INFO_BLOCK_SIZE: type and three sizes.</summary>
    private const int BlockInfoSize = Short + (3 * Word);

    /// <summary>Bytes in a simple reply header: magic, error and cookie.</summary>
    private const int SimpleReplySize = Word + Word + Long;

    /// <summary>Offset of the request type field.</summary>
    private const int TypeField = Word + Short;

    /// <summary>Offset of the request cookie field.</summary>
    private const int CookieField = TypeField + Short;

    /// <summary>Offset of the request offset field.</summary>
    private const int OffsetField = CookieField + Long;

    /// <summary>Offset of the request length field.</summary>
    private const int LengthField = OffsetField + Long;

    /// <summary>Registered exports by name.</summary>
    private readonly ConcurrentDictionary<string, BlockOverlay> _exports = new(StringComparer.Ordinal);

    /// <summary>Loopback listener.</summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Stops the accept loop.</summary>
    private readonly CancellationTokenSource _stop = new();

    /// <summary>Accept loop.</summary>
    private readonly Task _accepting;

    /// <summary>Connections that ended without NBD_CMD_DISC.</summary>
    private int _abruptDisconnects;

    /// <summary>Initializes a new instance of the <see cref="NbdServer"/> class and starts listening.</summary>
    internal NbdServer()
    {
        _listener.Start();
        _accepting = AcceptAsync();
    }

    /// <summary>Gets the loopback port.</summary>
    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Gets the number of connections that ended without NBD_CMD_DISC, as the recording connection does at a power cut.</summary>
    internal int AbruptDisconnects => Volatile.Read(ref _abruptDisconnects);

    /// <summary>Gets failures observed on connections.</summary>
    internal ConcurrentQueue<string> Failures { get; } = new();

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        _listener.Dispose();
        try
        {
            await _accepting.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
        }

        _stop.Dispose();
    }

    /// <summary>Registers an export.</summary>
    /// <param name="name">Export name.</param>
    /// <param name="overlay">Virtual disk.</param>
    internal void Add(string name, BlockOverlay overlay) => _exports[name] = overlay;

    /// <summary>Removes an export after its client disconnected.</summary>
    /// <param name="name">Export name.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Remove(string name) => _exports.TryRemove(name, out _);

    /// <summary>Writes a big-endian 64-bit value.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="value">Value.</param>
    /// <returns>Completion.</returns>
    private static ValueTask WriteAsync(NetworkStream stream, ulong value)
    {
        var bytes = new byte[sizeof(ulong)];
        BinaryPrimitives.WriteUInt64BigEndian(bytes, value);
        return stream.WriteAsync(bytes);
    }

    /// <summary>Reads exactly the requested number of bytes.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="count">Byte count.</param>
    /// <returns>The bytes.</returns>
    private static async ValueTask<byte[]> ReadAsync(NetworkStream stream, int count)
    {
        var bytes = new byte[count];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        return bytes;
    }

    /// <summary>Sends one option reply.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="option">Option being answered.</param>
    /// <param name="type">Reply type.</param>
    /// <param name="data">Reply data.</param>
    /// <returns>Completion.</returns>
    private static async ValueTask ReplyAsync(NetworkStream stream, uint option, uint type, byte[] data)
    {
        var header = new byte[ReplyHeaderSize];
        BinaryPrimitives.WriteUInt64BigEndian(header, ReplyMagic);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(Long), option);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(OptionPrefix), type);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(OptionHeaderSize), (uint)data.Length);
        await stream.WriteAsync(header).ConfigureAwait(false);
        await stream.WriteAsync(data).ConfigureAwait(false);
    }

    /// <summary>Builds NBD_INFO_EXPORT.</summary>
    /// <param name="overlay">Export.</param>
    /// <returns>Info payload.</returns>
    private static byte[] ExportInformation(BlockOverlay overlay)
    {
        var data = new byte[ExportInfoSize];
        BinaryPrimitives.WriteUInt16BigEndian(data, ExportInfo);
        BinaryPrimitives.WriteUInt64BigEndian(data.AsSpan(Short), (ulong)overlay.Size);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(Short + Long), TransmissionFlags);
        return data;
    }

    /// <summary>Builds NBD_INFO_BLOCK_SIZE.</summary>
    /// <returns>Info payload.</returns>
    private static byte[] BlockInformation()
    {
        var data = new byte[BlockInfoSize];
        BinaryPrimitives.WriteUInt16BigEndian(data, BlockSizeInfo);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Short), BlockOverlay.SectorSize);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Short + Word), PreferredBlock);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(Short + Word + Word), MaximumPayload);
        return data;
    }

    /// <summary>Sends a simple reply.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="error">Error code, zero on success.</param>
    /// <param name="cookie">Request cookie.</param>
    /// <param name="data">Read payload, or empty.</param>
    /// <returns>Completion.</returns>
    private static async ValueTask SimpleReplyAsync(NetworkStream stream, uint error, ulong cookie, ReadOnlyMemory<byte> data)
    {
        var header = new byte[SimpleReplySize];
        BinaryPrimitives.WriteUInt32BigEndian(header, SimpleReplyMagic);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(Word), error);
        BinaryPrimitives.WriteUInt64BigEndian(header.AsSpan(Word + Word), cookie);
        await stream.WriteAsync(header).ConfigureAwait(false);
        await stream.WriteAsync(data).ConfigureAwait(false);
    }

    /// <summary>Executes one validated request and replies.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="overlay">Export.</param>
    /// <param name="request">Request header.</param>
    /// <param name="payload">Write payload.</param>
    /// <returns>Completion.</returns>
    private static async Task ExecuteAsync(NetworkStream stream, BlockOverlay overlay, NbdRequest request, byte[] payload)
    {
        var data = ReadOnlyMemory<byte>.Empty;
        var error = 0U;
        switch (request.Type)
        {
            case ReadCommand:
            {
                var buffer = new byte[request.Length];
                overlay.Read(request.Offset, buffer);
                data = buffer;
                break;
            }

            case WriteCommand:
            {
                overlay.Write(request.Offset, payload, request.Fua);
                break;
            }

            case FlushCommand:
            {
                overlay.Flush();
                break;
            }

            case TrimCommand:
            {
                overlay.Trim(request.Offset, request.Length);
                break;
            }

            default:
            {
                error = InvalidError;
                break;
            }
        }

        await SimpleReplyAsync(stream, error, request.Cookie, data).ConfigureAwait(false);
    }

    /// <summary>Accepts connections until disposal.</summary>
    /// <returns>Completion.</returns>
    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            var client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    /// <summary>Serves one client connection.</summary>
    /// <param name="client">Accepted client.</param>
    /// <returns>Completion.</returns>
    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            try
            {
                var overlay = await NegotiateAsync(stream).ConfigureAwait(false);
                if (overlay is not null)
                {
                    await TransmitAsync(stream, overlay).ConfigureAwait(false);
                }
            }
            catch (Exception error) when (error is IOException or SocketException)
            {
                // A killed client closes or resets the connection, possibly mid-request; EndOfStreamException is an IOException.
                _ = Interlocked.Increment(ref _abruptDisconnects);
            }
            catch (Exception error) when (error is InvalidDataException or ObjectDisposedException)
            {
                Failures.Enqueue($"connection failed: {error.Message}");
            }
        }
    }

    /// <summary>Runs the fixed-newstyle handshake.</summary>
    /// <param name="stream">Connection.</param>
    /// <returns>The selected export, or null after an abort.</returns>
    /// <exception cref="InvalidDataException">The client sent an invalid option header.</exception>
    private async Task<BlockOverlay?> NegotiateAsync(NetworkStream stream)
    {
        await WriteAsync(stream, InitialMagic).ConfigureAwait(false);
        await WriteAsync(stream, OptionMagic).ConfigureAwait(false);
        await stream.WriteAsync(new byte[] { 0, (byte)HandshakeFlags }).ConfigureAwait(false);
        var noZeroes = (BinaryPrimitives.ReadUInt32BigEndian(await ReadAsync(stream, sizeof(uint)).ConfigureAwait(false)) & ClientNoZeroes) != 0;
        while (true)
        {
            var header = await ReadAsync(stream, OptionHeaderSize).ConfigureAwait(false);
            if (BinaryPrimitives.ReadUInt64BigEndian(header) != OptionMagic)
            {
                throw new InvalidDataException("Invalid option magic.");
            }

            var option = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(Long));
            var data = await ReadAsync(stream, (int)BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(OptionPrefix))).ConfigureAwait(false);
            var (done, overlay) = await AnswerAsync(stream, option, data, noZeroes).ConfigureAwait(false);
            if (done)
            {
                return overlay;
            }
        }
    }

    /// <summary>Answers one option.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="option">Option.</param>
    /// <param name="data">Option data.</param>
    /// <param name="noZeroes">Whether the client omitted legacy padding.</param>
    /// <returns>Whether negotiation ended, and the selected export.</returns>
    private async Task<(bool Done, BlockOverlay? Overlay)> AnswerAsync(NetworkStream stream, uint option, byte[] data, bool noZeroes)
    {
        if (option == AbortOption)
        {
            await ReplyAsync(stream, option, AckReply, []).ConfigureAwait(false);
            return (true, null);
        }

        if (option == ExportNameOption)
        {
            var overlay = _exports[Encoding.UTF8.GetString(data)];
            var reply = new byte[ExportReplySize + (noZeroes ? 0 : LegacyPadding)];
            BinaryPrimitives.WriteUInt64BigEndian(reply, (ulong)overlay.Size);
            BinaryPrimitives.WriteUInt16BigEndian(reply.AsSpan(Long), TransmissionFlags);
            await stream.WriteAsync(reply).ConfigureAwait(false);
            return (true, overlay);
        }

        if (option is not (InfoOption or GoOption))
        {
            await ReplyAsync(stream, option, UnsupportedReply, []).ConfigureAwait(false);
            return (false, null);
        }

        var name = Encoding.UTF8.GetString(data, sizeof(uint), (int)BinaryPrimitives.ReadUInt32BigEndian(data));
        if (!_exports.TryGetValue(name, out var selected))
        {
            await ReplyAsync(stream, option, UnknownReply, []).ConfigureAwait(false);
            return (false, null);
        }

        await ReplyAsync(stream, option, InfoReply, BlockInformation()).ConfigureAwait(false);
        await ReplyAsync(stream, option, InfoReply, ExportInformation(selected)).ConfigureAwait(false);
        await ReplyAsync(stream, option, AckReply, []).ConfigureAwait(false);
        return option == GoOption ? (true, selected) : (false, null);
    }

    /// <summary>Processes requests in receive order until disconnect.</summary>
    /// <param name="stream">Connection.</param>
    /// <param name="overlay">Selected export.</param>
    /// <returns>Completion.</returns>
    /// <exception cref="InvalidDataException">The client sent an invalid request header.</exception>
    private async Task TransmitAsync(NetworkStream stream, BlockOverlay overlay)
    {
        while (true)
        {
            var header = await ReadAsync(stream, RequestHeaderSize).ConfigureAwait(false);
            if (BinaryPrimitives.ReadUInt32BigEndian(header) != RequestMagic)
            {
                throw new InvalidDataException("Invalid request magic.");
            }

            var flags = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(Word));
            var type = BinaryPrimitives.ReadUInt16BigEndian(header.AsSpan(TypeField));
            var cookie = BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(CookieField));
            var offset = (long)BinaryPrimitives.ReadUInt64BigEndian(header.AsSpan(OffsetField));
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(LengthField));
            if (type == DisconnectCommand)
            {
                return;
            }

            var payload = type == WriteCommand ? await ReadAsync(stream, length).ConfigureAwait(false) : [];
            if (type != FlushCommand && !overlay.IsValid(offset, length))
            {
                Failures.Enqueue($"rejected request type {type} offset {offset} length {length}");
                await SimpleReplyAsync(stream, InvalidError, cookie, ReadOnlyMemory<byte>.Empty).ConfigureAwait(false);
                continue;
            }

            await ExecuteAsync(stream, overlay, new(type, (flags & FuaFlag) != 0, cookie, offset, length), payload).ConfigureAwait(false);
        }
    }
}
