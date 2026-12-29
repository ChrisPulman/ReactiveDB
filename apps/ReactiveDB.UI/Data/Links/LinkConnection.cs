// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Reaches the server of a database link. Every operation uses a connection of its own, because a failed operation ends the connection.</summary>
/// <param name="target">Where the server is.</param>
/// <param name="identity">Who the client is, owned by this instance.</param>
internal sealed class LinkConnection(LinkTarget target, LinkIdentity identity) : IDisposable
{
    /// <summary>Seconds after which a server that does not answer counts as unreachable.</summary>
    private const int Timeout = 30;

    /// <summary>Seconds for each address when several are known.</summary>
    private const int ShortTimeout = 8;

    /// <summary>What a user must know when the answer to a command is missing. Nobody but the owner can tell whether it was executed.</summary>
    private const string Uncertainty = "The command may have been executed, so check the data before you run it again.";

    /// <summary>Keeps the credential of the own certificate open from the first connection on.</summary>
    private readonly Lazy<Task<LinkCredential>> _credential = new(() => LinkCredential.HoldClientAsync(
        identity.Certificate,
        target.CheckRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck));

    /// <summary>Names of operations that were sent without an answer. A query among them can have become a command before.</summary>
    private readonly ConcurrentDictionary<string, bool> _unanswered = new(StringComparer.Ordinal);

    /// <summary>Position of the address that answered last.</summary>
    private int _host;

    /// <summary>Latest list of the server, or null when it does not list its operations.</summary>
    private volatile LinkOperation[]? _operations;

    /// <summary>Gets the fingerprint of the own certificate, which tells two invitations for the same database apart.</summary>
    internal string Fingerprint { get; } = LinkFingerprint.Of(identity.Certificate);

    /// <summary>Gets the operations that the server listed last, or null when it does not list them.</summary>
    internal LinkOperation[]? Operations => _operations;

    /// <summary>Gets the name that the certificate of the server must contain.</summary>
    private string ServerName => target.ServerName.Length == 0 ? target.Hosts[_host] : target.ServerName;

    /// <summary>Gets how revoked certificates are recognized.</summary>
    private X509RevocationMode Mode => target.CheckRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_credential.IsValueCreated)
        {
            _ = ReleaseAsync();
        }

        identity.Dispose();
    }

    /// <summary>Verifies the identity of the server without asking for an operation.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Fingerprint of the certificate that the server showed.</returns>
    internal async Task<string> IdentifyAsync(CancellationToken cancellationToken)
    {
        var socket = await ReachAsync(cancellationToken).ConfigureAwait(false);
        await using var stream = await SecureAsync(
            socket,
            waiting => DatabaseLinkTls.ConnectAsync(new NetworkStream(socket, true), ServerName, identity.Certificate, identity.Authorities, Mode, waiting),
            cancellationToken).ConfigureAwait(false);
        return LinkFingerprint.Of(stream.RemoteCertificate!);
    }

    /// <summary>Verifies both identities and asks for the operations of the server.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The operations, or null when the server does not list them.</returns>
    /// <exception cref="AuthenticationException">The server refused the client certificate, or its own identity could not be verified.</exception>
    internal async Task<LinkOperation[]?> ListAsync(CancellationToken cancellationToken)
    {
        LinkOperation[]? operations;
        try
        {
            operations = await AskAsync(LinkProtocol.ListOperation, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException)
        {
            // Either the list failed on the server or the certificate was refused. An unknown operation tells them apart.
            operations = await AskAsync("reactivedb.unknown", cancellationToken).ConfigureAwait(false);
        }

        _operations = operations;
        return operations;
    }

    /// <summary>Asks the server what an operation is now, because the owner can replace a query by a command with the same name.</summary>
    /// <param name="name">Name.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The query.</returns>
    /// <exception cref="InputException">The server does not offer it as a query any more.</exception>
    /// <exception cref="IOException">The server cannot be reached.</exception>
    /// <exception cref="AuthenticationException">The server refused the client certificate.</exception>
    internal async Task<LinkOperation> FindQueryAsync(string name, CancellationToken cancellationToken)
    {
        var operation = LinkOperation.Find(await ListAsync(cancellationToken).ConfigureAwait(false), name);
        if (operation is { IsCommand: false })
        {
            _ = _unanswered.TryRemove(name, out _);
            return operation;
        }

        var problem = operation is null
            ? $"{target.Name} does not offer '{name}' any more, so it was not run. Ask the owner of the database."
            : $"'{name}' is a command now, so it was not run. To run it, open it from the explorer.";
        const string earlier = " An earlier request got no answer. It may have been executed as a command, so check the data.";
        throw new InputException(_unanswered.ContainsKey(name) ? $"{problem}{earlier}" : problem);
    }

    /// <summary>
    /// Runs one operation. From the moment a command can have been sent until its answer has arrived, every other end is reported as uncertain.
    /// The owner can have replaced a query by a command, so the end of a query is certain only when the server still lists it as one.
    /// </summary>
    /// <param name="operation">Operation, whose columns are empty when they are not known.</param>
    /// <param name="cancellationToken">Stops waiting. The server may still finish a command.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="UncertainCommandException">The command may have been executed.</exception>
    /// <exception cref="UnauthorizedAccessException">The server does not offer the operation to this certificate.</exception>
    /// <exception cref="InvalidOperationException">The operation failed on the server.</exception>
    /// <exception cref="IOException">The server cannot be reached, or the connection was lost.</exception>
    internal async Task<StatementResult> RunAsync(LinkOperation operation, CancellationToken cancellationToken)
    {
        await using var client = await ConnectAsync(cancellationToken).ConfigureAwait(false);

        // Nothing was sent until here, so a command that is canceled now has certainly not been executed.
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            return LinkResponse.Read(operation.Name, await client.ExecuteAsync(operation.Name, cancellationToken).ConfigureAwait(false), operation.Columns, cancellationToken);
        }
        catch (UnauthorizedAccessException error)
        {
            throw new UnauthorizedAccessException($"{target.Name} does not offer '{operation.Name}' to this certificate. Check the name, or ask the owner of the database for access.", error);
        }
        catch (IOException error)
        {
            await ExplainAsync(operation, error, cancellationToken).ConfigureAwait(false);
            throw;
        }
        catch (OperationCanceledException error)
        {
            throw Unanswered(operation, error);
        }
        catch (Exception error) when (error is not ArgumentException)
        {
            // The database refuses an invalid name before it sends anything. Any other failure means that the answer makes no sense.
            if (!operation.IsCommand && await IsStillQueryAsync(operation.Name, cancellationToken).ConfigureAwait(false))
            {
                throw;
            }

            throw new UncertainCommandException($"The answer of {target.Name} to '{operation.Name}' cannot be read. {Uncertainty}", error);
        }
    }

    /// <summary>Opens a persistent reactive connection using the existing certificate and address selection.</summary>
    /// <param name="cancellationToken">Stops connection establishment.</param>
    /// <returns>The owned reactive client.</returns>
    internal async Task<DatabaseLinkClient> ConnectReactiveAsync(CancellationToken cancellationToken)
    {
        var socket = await ReachAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SecureAsync(
                socket,
                waiting => DatabaseLinkClient.ConnectReactiveAsync(new NetworkStream(socket, true), ServerName, identity.Certificate, identity.Authorities, Mode, waiting),
                cancellationToken).ConfigureAwait(false);
        }
        catch (IOException) when (!cancellationToken.IsCancellationRequested)
        {
            // A revoked client and a dropped connection can both see EOF during negotiation.
            _ = await ListAsync(cancellationToken).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Finds out why no answer came. A server that still answers has failed to run a query, but it can have executed a command before the answer was lost.</summary>
    /// <param name="operation">Operation.</param>
    /// <param name="error">Failure.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Never completes without an error.</returns>
    /// <exception cref="UncertainCommandException">The outcome of the command is not known.</exception>
    /// <exception cref="InvalidOperationException">The query failed on the server.</exception>
    /// <exception cref="IOException">The connection was lost while a query was running.</exception>
    private async Task ExplainAsync(LinkOperation operation, IOException error, CancellationToken cancellationToken)
    {
        _unanswered[operation.Name] = true;
        LinkOperation[]? operations;
        try
        {
            operations = await ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            var loss = $"The connection to {target.Name} was lost while '{operation.Name}' was running.";
            var reason = error.GetBaseException().Message;
            throw operation.IsCommand ? new UncertainCommandException($"{loss} {Uncertainty} {reason}", error) { IsUnreachable = true } : new IOException($"{loss} {reason}", error);
        }
        catch (OperationCanceledException stop)
        {
            throw Unanswered(operation, stop);
        }
        catch (Exception refusal) when (operation.IsCommand)
        {
            throw new UncertainCommandException($"The answer to '{operation.Name}' was lost. {Uncertainty} {refusal.Message}", refusal);
        }

        if (operation.IsCommand || LinkOperation.Find(operations, operation.Name) is not { IsCommand: false })
        {
            throw new UncertainCommandException(
                $"{target.Name} did not confirm '{operation.Name}'. {Uncertainty} The owner of the database sees in the list of activities whether it was executed.",
                error);
        }

        const string cause = "Often it took longer than the owner allows, or the answer is larger than 1 MiB. The owner of the database sees the reason in the list of activities.";
        throw new InvalidOperationException($"'{operation.Name}' failed on {target.Name}. {cause}", error);
    }

    /// <summary>Asks whether an operation is a query now.</summary>
    /// <param name="name">Name.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Whether the server lists it as a query. Without a list, nobody knows.</returns>
    private async Task<bool> IsStillQueryAsync(string name, CancellationToken cancellationToken)
    {
        try
        {
            return LinkOperation.Find(await ListAsync(cancellationToken).ConfigureAwait(false), name) is { IsCommand: false };
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            // A server that cannot be asked can have changed the operation too.
            return false;
        }
    }

    /// <summary>Describes an operation whose answer the user did not wait for.</summary>
    /// <param name="operation">Operation.</param>
    /// <param name="stop">Cancellation.</param>
    /// <returns>The error to throw. A query is only canceled, but its end is not known either.</returns>
    private Exception Unanswered(LinkOperation operation, OperationCanceledException stop)
    {
        _unanswered[operation.Name] = true;
        return operation.IsCommand
            ? new UncertainCommandException($"You stopped waiting before {target.Name} confirmed '{operation.Name}'. {Uncertainty}", stop)
            : new UnansweredRequestException($"You stopped waiting for the answer of {target.Name} to '{operation.Name}'.", stop, stop.CancellationToken);
    }

    /// <summary>Asks for a list. Only an answer proves that the server accepts the certificate, because a handshake ends before the server checks it.</summary>
    /// <param name="operation">Reserved name.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>The operations, or null when the server does not offer the list.</returns>
    /// <exception cref="AuthenticationException">The server refused the client certificate.</exception>
    private async Task<LinkOperation[]?> AskAsync(string operation, CancellationToken cancellationToken)
    {
        await using var client = await ConnectAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return LinkResponse.Operations(await client.ExecuteAsync(operation, cancellationToken).ConfigureAwait(false));
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (IOException error) when (error is not EndOfStreamException || operation != LinkProtocol.ListOperation)
        {
            throw Refusal(error);
        }
    }

    /// <summary>Opens an authenticated connection for operations.</summary>
    /// <param name="cancellationToken">Stops the connection.</param>
    /// <returns>The owned client.</returns>
    private async Task<DatabaseLinkClient> ConnectAsync(CancellationToken cancellationToken)
    {
        var socket = await ReachAsync(cancellationToken).ConfigureAwait(false);
        return await SecureAsync(
            socket,
            waiting => DatabaseLinkClient.ConnectAsync(new NetworkStream(socket, true), ServerName, identity.Certificate, identity.Authorities, Mode, waiting),
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Connects to the first address that answers, starting with the one that worked before.</summary>
    /// <param name="cancellationToken">Stops the connection.</param>
    /// <returns>The connected socket.</returns>
    /// <exception cref="IOException">Nothing answers at any address.</exception>
    private async Task<Socket> ReachAsync(CancellationToken cancellationToken)
    {
        _ = await _credential.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
        var seconds = target.Hosts.Count == 1 ? Timeout : ShortTimeout;
        Exception? failure = null;
        for (var attempt = 0; attempt < target.Hosts.Count; attempt++)
        {
            var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            waiting.CancelAfter(TimeSpan.FromSeconds(seconds));
            try
            {
                await AttachAsync(socket, target.Hosts[_host], waiting.Token).ConfigureAwait(false);
                return socket;
            }
            catch (Exception error) when (!cancellationToken.IsCancellationRequested && error is SocketException or NotSupportedException or OperationCanceledException)
            {
                socket.Dispose();
                failure = error;
                _host = (_host + 1) % target.Hosts.Count;
            }
            catch
            {
                socket.Dispose();

                // A socket can report the cancellation as an ordinary failure.
                cancellationToken.ThrowIfCancellationRequested();
                throw;
            }
        }

        var detail = failure switch
        {
            SocketException { SocketErrorCode: not SocketError.OperationAborted } => failure.Message,
            NotSupportedException => "This computer cannot use IPv6 addresses.",
            _ => $"Nothing answered within {seconds} seconds.",
        };
        throw new IOException($"{target.Addresses()} cannot be reached. Check that the database is shared now, the address and port, and the firewall of that computer. {detail}", failure);
    }

    /// <summary>Closes the held credential, at once unless it is still being opened.</summary>
    /// <returns>Completion when it is closed.</returns>
    private async Task ReleaseAsync() => (await _credential.Value.ConfigureAwait(false)).Dispose();

    /// <summary>Connects a socket to a host. On this computer, the address on which databases are shared comes first, because Windows waits two seconds at one where nothing listens.</summary>
    /// <param name="socket">Socket.</param>
    /// <param name="host">Name or address.</param>
    /// <param name="cancellationToken">Stops the attempt.</param>
    /// <returns>Completion when it is connected.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ValueTask AttachAsync(Socket socket, string host, CancellationToken cancellationToken) => host.Equals(LinkAddresses.Localhost, StringComparison.OrdinalIgnoreCase)
        ? socket.ConnectAsync([LinkAddresses.OnlyThisComputer, IPAddress.IPv6Loopback], target.Port, cancellationToken)
        : socket.ConnectAsync(host, target.Port, cancellationToken);

    /// <summary>Explains why the connection can end before the server confirms access.</summary>
    /// <param name="error">Error of the connection.</param>
    /// <returns>The error to throw.</returns>
    private AuthenticationException Refusal(Exception error)
    {
        var advice = $"Ask the owner to check Activity to see whether {target.Name} refused the client certificate or authentication timed out.";
        return new($"The connection ended before access was confirmed. {advice} {error.GetBaseException().Message}", error);
    }

    /// <summary>Proves both identities on a connected socket.</summary>
    /// <typeparam name="T">Encrypted connection.</typeparam>
    /// <param name="socket">Connected socket, closed after a failure.</param>
    /// <param name="connect">Starts encryption.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The encrypted connection.</returns>
    /// <exception cref="IOException">The program at the address does not answer like a database link.</exception>
    /// <exception cref="AuthenticationException">The identity of the server could not be verified, or the server refused the client certificate.</exception>
    private async Task<T> SecureAsync<T>(Socket socket, Func<CancellationToken, Task<T>> connect, CancellationToken cancellationToken)
    {
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        waiting.CancelAfter(TimeSpan.FromSeconds(Timeout));
        try
        {
            return await connect(waiting.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested)
        {
            socket.Dispose();
            throw new IOException($"{target.Address(_host)} did not answer within {Timeout} seconds. Check the port, and whether a ReactiveDB database link listens there.", error);
        }
        catch (IOException error) when (!waiting.IsCancellationRequested)
        {
            socket.Dispose();
            const string advice = "Ask the owner to check Activity for a timeout or a certificate problem.";
            throw new IOException($"The connection to {target.Address(_host)} ended during TLS authentication. {advice} {error.Message}", error);
        }
        catch (AuthenticationException error)
        {
            socket.Dispose();
            if (error.GetBaseException() is not AuthenticationException)
            {
                // The peer can close during TLS or before the first answer, depending on the TLS version.
                throw Refusal(error);
            }

            var revocation = target.CheckRevocation ? ", and whether revocation can be checked" : string.Empty;
            var advice = $"If the owner has replaced the certificates, ask for a new invitation. Otherwise check the address and the certificate authority{revocation}.";
            throw new AuthenticationException($"The identity of {target.Name} could not be verified. {advice} {error.GetBaseException().Message}", error);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
