// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace ReactiveDB.PowerLoss;

/// <summary>A loopback line channel that QEMU connects to as a socket character device client.</summary>
internal sealed class LineChannel : IAsyncDisposable
{
    /// <summary>Loopback listener for one connection.</summary>
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Received lines.</summary>
    private readonly Channel<string> _lines = Channel.CreateUnbounded<string>();

    /// <summary>Accepted connection, once connected.</summary>
    private TcpClient? _client;

    /// <summary>Receive loop.</summary>
    private Task? _receiving;

    /// <summary>Initializes a new instance of the <see cref="LineChannel"/> class.</summary>
    /// <param name="observer">Optional observer called for every line in receive order.</param>
    internal LineChannel(Action<string>? observer = null)
    {
        Observer = observer;
        _listener.Start();
    }

    /// <summary>Gets the loopback port.</summary>
    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Gets the observer called for every line.</summary>
    private Action<string>? Observer { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _listener.Dispose();
        _client?.Dispose();
        if (_receiving is not null)
        {
            await _receiving.ConfigureAwait(false);
        }
    }

    /// <summary>Accepts the QEMU connection and starts receiving.</summary>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>Completion.</returns>
    internal async Task AcceptAsync(CancellationToken cancellationToken)
    {
        _client = await _listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
        _client.NoDelay = true;
        _receiving = ReceiveAsync(_client.GetStream());
    }

    /// <summary>Waits for the next line.</summary>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The line.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ValueTask<string> ReadAsync(CancellationToken cancellationToken) => _lines.Reader.ReadAsync(cancellationToken);

    /// <summary>Waits for the next line, or returns null once the connection has closed.</summary>
    /// <param name="cancellationToken">Cancels waiting.</param>
    /// <returns>The line, or null.</returns>
    internal async ValueTask<string?> TryReadAsync(CancellationToken cancellationToken) =>
        await _lines.Reader.WaitToReadAsync(cancellationToken).ConfigureAwait(false) && _lines.Reader.TryRead(out var line) ? line : null;

    /// <summary>Sends one line.</summary>
    /// <param name="line">Line without terminator.</param>
    /// <returns>Completion.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ValueTask WriteAsync(string line) => _client!.GetStream().WriteAsync(Encoding.UTF8.GetBytes($"{line}\n"));

    /// <summary>Splits received bytes into lines.</summary>
    /// <param name="stream">Connection.</param>
    /// <returns>Completion.</returns>
    private async Task ReceiveAsync(NetworkStream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8);
        try
        {
            while (await reader.ReadLineAsync().ConfigureAwait(false) is { } line)
            {
                Observer?.Invoke(line);
                await _lines.Writer.WriteAsync(line).ConfigureAwait(false);
            }
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or SocketException)
        {
            // The virtual machine was killed or powered off.
        }

        _ = _lines.Writer.TryComplete();
    }
}
