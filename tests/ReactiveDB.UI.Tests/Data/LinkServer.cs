// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>A loopback database link server.</summary>
internal sealed class LinkServer : IAsyncDisposable
{
    /// <summary>Stops the server.</summary>
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Loopback listener.</summary>
    private TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>Completes while the server listens.</summary>
    private TaskCompletionSource _listening = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Connections that end after their request was executed, without an answer.</summary>
    private int _losses;

    /// <summary>Accept loop.</summary>
    private Task _serving = Task.CompletedTask;

    /// <summary>Gets the certificates.</summary>
    internal LinkCertificates Certificates { get; } = new();

    /// <summary>Gets the served database.</summary>
    internal Database Database { get; } = new();

    /// <summary>Gets or sets what happens after a connection was accepted, before the server proves its identity, or null.</summary>
    internal Func<Task>? Accepted { get; set; }

    /// <summary>Gets or sets what happens instead of an answer that is lost, or null. The request was executed before.</summary>
    internal Func<Stream, Task>? Losing { get; set; }

    /// <summary>Gets the listening port.</summary>
    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _stopping.CancelAsync();
        await _serving;
        _listener.Dispose();
        _stopping.Dispose();
        Certificates.Dispose();
    }

    /// <summary>Starts a server.</summary>
    /// <param name="queries">Registered queries.</param>
    /// <param name="commands">Registered commands.</param>
    /// <returns>The running server.</returns>
    internal static LinkServer Start(Dictionary<string, string> queries, Dictionary<string, string>? commands = null)
    {
        var server = new LinkServer();
        server._listener.Start();
        server._listening.SetResult();
        server._serving = server.ServeAsync(new(server.Database, queries, commands ?? [], static (_, _, _) => ValueTask.FromResult(true)), commands ?? []);
        return server;
    }

    /// <summary>Loses the answers of the next connections. Their commands are executed before.</summary>
    /// <param name="connections">Number of connections.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void LoseAnswers(int connections) => Volatile.Write(ref _losses, connections);

    /// <summary>Stops listening for a while.</summary>
    /// <returns>The port to listen at again.</returns>
    internal int Suspend()
    {
        var port = Port;
        Volatile.Write(ref _listening, new(TaskCreationOptions.RunContinuationsAsynchronously));
        _listener.Dispose();
        return port;
    }

    /// <summary>Listens again.</summary>
    /// <param name="port">Port of the server before.</param>
    internal void Resume(int port)
    {
        var listener = new TcpListener(IPAddress.Loopback, port);
        listener.Start();
        Volatile.Write(ref _listener, listener);
        _listening.SetResult();
    }

    /// <summary>Serves connections until the server stops.</summary>
    /// <param name="server">Registered operations.</param>
    /// <param name="commands">Commands that are executed when their answer is lost.</param>
    /// <returns>Completion of the server.</returns>
    private async Task ServeAsync(DatabaseLinkServer server, Dictionary<string, string> commands)
    {
        using var credential = await LinkCredential.HoldServerAsync(Certificates.Server);
        while (!_stopping.IsCancellationRequested)
        {
            try
            {
                await Volatile.Read(ref _listening).Task.WaitAsync(_stopping.Token);
                using var socket = await Volatile.Read(ref _listener).AcceptTcpClientAsync(_stopping.Token);
                await (Accepted?.Invoke() ?? Task.CompletedTask);
                if (Volatile.Read(ref _losses) > 0)
                {
                    _losses--;
                    await LoseAsync(socket.GetStream(), commands);
                    continue;
                }

                await server.ServeAsync(socket.GetStream(), Certificates.Server, [Certificates.Root], X509RevocationMode.NoCheck, _stopping.Token);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                // Each client disconnects after its operation, some are refused, and operations can fail.
            }
        }
    }

    /// <summary>Executes one request, and ends the connection instead of answering.</summary>
    /// <param name="transport">Connection.</param>
    /// <param name="commands">Registered commands.</param>
    /// <returns>Completion of the connection.</returns>
    private async Task LoseAsync(NetworkStream transport, Dictionary<string, string> commands)
    {
        await using var stream = await DatabaseLinkTls.AcceptAsync(transport, Certificates.Server, [Certificates.Root], X509RevocationMode.NoCheck, _stopping.Token);
        var length = new byte[sizeof(int)];
        await stream.ReadExactlyAsync(length, _stopping.Token);
        var request = new byte[BinaryPrimitives.ReadInt32BigEndian(length)];
        await stream.ReadExactlyAsync(request, _stopping.Token);

        // The version comes before the name.
        if (commands.TryGetValue(System.Text.Encoding.ASCII.GetString(request.AsSpan(1)), out var sql))
        {
            _ = await Database.ExecuteSqlAsync(sql, _stopping.Token);
        }

        await (Losing?.Invoke(stream) ?? Task.CompletedTask);
    }
}
