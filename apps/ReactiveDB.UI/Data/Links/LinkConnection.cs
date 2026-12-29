// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;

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

    /// <summary>Position of the address that answered last.</summary>
    private int _host;

    /// <summary>Gets the fingerprint of the own certificate, which tells two invitations for the same database apart.</summary>
    internal string Fingerprint { get; } = LinkFingerprint.Of(identity.Certificate);

    /// <summary>Gets the name that the certificate of the server must contain.</summary>
    private string ServerName => target.ServerName.Length == 0 ? target.Hosts[_host] : target.ServerName;

    /// <summary>Gets how revoked certificates are recognized.</summary>
    private X509RevocationMode Mode => target.CheckRevocation ? X509RevocationMode.Online : X509RevocationMode.NoCheck;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => identity.Dispose();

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
        try
        {
            return await AskAsync(LinkProtocol.ListOperation, cancellationToken).ConfigureAwait(false);
        }
        catch (EndOfStreamException)
        {
            // Either the list failed on the server or the certificate was refused. An unknown operation tells them apart.
            return await AskAsync("reactivedb.unknown", cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Runs one operation.</summary>
    /// <param name="operation">Operation, whose columns are empty when they are not known.</param>
    /// <param name="cancellationToken">Stops waiting. The server may still finish a command.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="UnauthorizedAccessException">The server does not offer the operation to this certificate.</exception>
    /// <exception cref="InvalidOperationException">The operation failed on the server.</exception>
    /// <exception cref="IOException">The server cannot be reached, or the connection was lost.</exception>
    internal async Task<StatementResult> RunAsync(LinkOperation operation, CancellationToken cancellationToken)
    {
        await using var client = await ConnectAsync(cancellationToken).ConfigureAwait(false);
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

    /// <summary>Finds out why no answer came: a server that still answers has failed to run the operation.</summary>
    /// <param name="operation">Operation.</param>
    /// <param name="error">Failure.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>Never completes without an error.</returns>
    /// <exception cref="InvalidOperationException">The operation failed on the server.</exception>
    /// <exception cref="IOException">The connection was lost.</exception>
    private async Task ExplainAsync(LinkOperation operation, IOException error, CancellationToken cancellationToken)
    {
        try
        {
            _ = await ListAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException)
        {
            var advice = operation.IsCommand ? "It may have been completed, so check the data before you run it again. " : string.Empty;
            throw new IOException($"The connection to {target.Name} was lost while '{operation.Name}' was running. {advice}{error.Message}", error);
        }

        var cause = operation.IsCommand
            ? "Often another change of the database was not finished yet, so try again later. It can also have taken longer than the owner allows."
            : "Often it took longer than the owner allows, or the answer is larger than 1 MiB.";
        throw new InvalidOperationException($"'{operation.Name}' failed on {target.Name}. {cause} The owner of the database sees the reason in the list of activities.", error);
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
