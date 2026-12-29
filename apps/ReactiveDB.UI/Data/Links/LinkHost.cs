// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Accepts encrypted connections for one open database and runs the operations that its owner shared.</summary>
internal sealed class LinkHost : IAsyncDisposable
{
    /// <summary>Largest number of open connections. Further ones wait until one closes.</summary>
    internal const int MaximumConnections = 64;

    /// <summary>First port that every account can use on Linux and macOS.</summary>
    private const int FirstOpenPort = 1024;

    /// <summary>Largest number of operations that run at the same time, so that clients cannot use the whole computer.</summary>
    private const int MaximumRunning = 4;

    /// <summary>Time between two attempts while the computer cannot accept connections, for example because too many files are open.</summary>
    private static readonly TimeSpan Pause = TimeSpan.FromMilliseconds(100);

    /// <summary>What connections share.</summary>
    private readonly LinkHostContext _context;

    /// <summary>Accepts connections.</summary>
    private readonly TcpListener _listener;

    /// <summary>Stops everything.</summary>
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Limits the open connections.</summary>
    private readonly SemaphoreSlim _slots = new(MaximumConnections);

    /// <summary>Protects the list of conversations.</summary>
    private readonly Lock _gate = new();

    /// <summary>Open connections and their work.</summary>
    private readonly Dictionary<LinkConversation, Task> _conversations = [];

    /// <summary>Accept loop.</summary>
    private Task _accepting = Task.CompletedTask;

    /// <summary>One after the server was stopped.</summary>
    private int _stopped;

    /// <summary>Initializes a new instance of the <see cref="LinkHost"/> class.</summary>
    /// <param name="context">What connections share.</param>
    /// <param name="listener">Started listener.</param>
    private LinkHost(LinkHostContext context, TcpListener listener)
    {
        _context = context;
        _listener = listener;
    }

    /// <summary>Gets the listening port.</summary>
    internal int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>Gets a signal raised after a client connected or left, on a worker thread.</summary>
    internal Signal<RxVoid> Changed { get; } = new();

    /// <summary>Stops listening, closes every connection and stops running operations.</summary>
    /// <returns>Completion after the last operation has ended.</returns>
    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _stopped, 1) != 0)
        {
            return;
        }

        await _stopping.CancelAsync().ConfigureAwait(false);
        _listener.Dispose();
        await _accepting.ConfigureAwait(false);
        Task[] open;
        lock (_gate)
        {
            open = [.. _conversations.Values];
        }

        await Task.WhenAll(open).ConfigureAwait(false);

        // A shared evaluation ends after its last watcher and can still read the database, which its owner closes next.
        for (var slot = 0; slot < MaximumRunning; slot++)
        {
            await _context.Running.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        }

        _context.Dispose();
        _slots.Dispose();
        _stopping.Dispose();
        Changed.Dispose();
    }

    /// <summary>Starts a server.</summary>
    /// <param name="session">Shared database, which must stay open until the server has stopped.</param>
    /// <param name="endpoint">Address and port. Port 0 selects a free one.</param>
    /// <param name="certificate">Identity of this computer with its private key, owned by the server from now on.</param>
    /// <param name="authorities">Authorities whose client certificates are accepted, owned by the server from now on.</param>
    /// <param name="rules">Operations and clients.</param>
    /// <param name="activity">Receives every request.</param>
    /// <returns>The running server.</returns>
    /// <exception cref="IOException">Another program uses the port, or the port needs more rights.</exception>
    internal static LinkHost Start(
        IDataSession session,
        IPEndPoint endpoint,
        X509Certificate2 certificate,
        X509Certificate2Collection authorities,
        LinkRules rules,
        LinkActivity activity)
    {
        var context = new LinkHostContext(session, certificate, authorities, activity, new(MaximumRunning)) { Rules = rules };
        try
        {
            var host = new LinkHost(context, Listen(endpoint));
            host._accepting = Task.Run(host.AcceptAsync);
            return host;
        }
        catch
        {
            context.Dispose();
            throw;
        }
    }

    /// <summary>Explains why a port cannot be used. Windows denies ports that it keeps for itself, for example for virtual machines, or that a program uses alone.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="port">Port.</param>
    /// <returns>Plain message.</returns>
    internal static string Explain(SocketException error, int port) => error.SocketErrorCode switch
    {
        SocketError.AddressAlreadyInUse => $"Port {port} is used by another program. Choose another port.",
        SocketError.AccessDenied when port < FirstOpenPort => $"Port {port} is not allowed for this account. Choose a port above {FirstOpenPort - 1}.",
        SocketError.AccessDenied => $"Port {port} is reserved on this computer. Choose another port.",
        _ => $"Port {port} cannot be opened. {error.Message}",
    };

    /// <summary>Counts the requests that the database works on now.</summary>
    /// <returns>The number, which never exceeds the number that is allowed at the same time.</returns>
    internal int Running() => MaximumRunning - _context.Running.CurrentCount;

    /// <summary>Lists the clients that are connected now.</summary>
    /// <returns>The clients, each once.</returns>
    internal IReadOnlyList<SharedClient> Connected()
    {
        var clients = new List<SharedClient>();
        lock (_gate)
        {
            foreach (var conversation in _conversations.Keys)
            {
                if (conversation.Client is { } client && !clients.Exists(other => other.Fingerprint == client.Fingerprint))
                {
                    clients.Add(client);
                }
            }
        }

        return clients;
    }

    /// <summary>Changes the operations and clients. Running operations of a client that lost its access are stopped and its connections close.</summary>
    /// <param name="rules">New rules.</param>
    internal void Update(LinkRules rules)
    {
        _context.Rules = rules;
        lock (_gate)
        {
            foreach (var conversation in _conversations.Keys)
            {
                conversation.Recheck(rules);
            }
        }
    }

    /// <summary>Opens the port.</summary>
    /// <param name="endpoint">Address and port.</param>
    /// <returns>The started listener.</returns>
    /// <exception cref="IOException">The port cannot be used.</exception>
    private static TcpListener Listen(IPEndPoint endpoint)
    {
        var listener = new TcpListener(endpoint);
        try
        {
            if (endpoint.Address.Equals(IPAddress.IPv6Any))
            {
                listener.Server.DualMode = true;
            }

            if (OperatingSystem.IsWindows())
            {
                // Without this, another program of any user could take over the port.
                listener.ExclusiveAddressUse = true;
            }

            listener.Start();
            return listener;
        }
        catch (SocketException error)
        {
            listener.Dispose();

            // A socket failure as the cause would read as a server that cannot be reached.
            throw new IOException(Explain(error, endpoint.Port), error.HResult);
        }
    }

    /// <summary>Accepts connections until the server stops.</summary>
    /// <returns>Completion of the loop.</returns>
    private async Task AcceptAsync()
    {
        using var credential = await LinkCredential.HoldServerAsync(_context.Certificate).ConfigureAwait(false);
        using var pause = new PeriodicTimer(Pause);
        while (!_stopping.IsCancellationRequested)
        {
            Socket? socket = null;
            try
            {
                await _slots.WaitAsync(_stopping.Token).ConfigureAwait(false);
                socket = await _listener.AcceptSocketAsync(_stopping.Token).ConfigureAwait(false);
                Serve(socket);
            }
            catch (Exception error) when (error is OperationCanceledException or ObjectDisposedException)
            {
                return;
            }
            catch (SocketException error)
            {
                // The client gave up before it was served, which Windows reports while accepting, or the computer cannot accept connections at the moment.
                socket?.Dispose();
                _ = _slots.Release();
                if (socket is null && error.SocketErrorCode is not (SocketError.ConnectionReset or SocketError.ConnectionAborted))
                {
                    _ = await pause.WaitForNextTickAsync(CancellationToken.None).ConfigureAwait(false);
                }
            }
        }
    }

    /// <summary>Starts a conversation.</summary>
    /// <param name="socket">Accepted connection.</param>
    /// <exception cref="SocketException">The client has broken the connection already.</exception>
    private void Serve(Socket socket)
    {
        var conversation = new LinkConversation(_context, socket, _stopping.Token);
        lock (_gate)
        {
            // The entry exists before the work can finish and remove it.
            _conversations.Add(conversation, Task.Run(() => ServeAsync(conversation)));
        }
    }

    /// <summary>Follows a conversation until it ends.</summary>
    /// <param name="conversation">Connection.</param>
    /// <returns>Completion of the conversation, which never fails.</returns>
    private async Task ServeAsync(LinkConversation conversation)
    {
        try
        {
            await conversation.RunAsync(() => Changed.OnNext(RxVoid.Default)).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
            {
                // New rules must not reach a conversation while it is disposed.
                conversation.Dispose();
            }

            _ = _slots.Release();
            Changed.OnNext(RxVoid.Default);
            lock (_gate)
            {
                // The server waits for its conversations before it is disposed, so leaving the list is the last step.
                _ = _conversations.Remove(conversation);
            }
        }
    }
}
