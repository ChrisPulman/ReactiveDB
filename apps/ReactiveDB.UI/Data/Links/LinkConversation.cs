// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Links;

/// <summary>One connection of a client: it proves its identity, then asks for one operation after another.</summary>
internal sealed class LinkConversation : IDisposable
{
    /// <summary>Text of an answer that contains every row.</summary>
    private const string Done = "OK";

    /// <summary>Reason of a failure when the client did not wait.</summary>
    private const string Left = "the client closed the connection before the answer was complete";

    /// <summary>Reason of a failure when the owner changed the rules after a request was accepted.</summary>
    private const string Outdated = "The sharing rules changed.";

    /// <summary>Text for a client whose access ended, or that was never known.</summary>
    private const string Unknown = "Refused: this certificate was withdrawn or never invited";

    /// <summary>Text of an answer that nobody received.</summary>
    private const string Unanswered = "Completed, but the client did not receive the answer";

    /// <summary>Time in which a client has to prove its identity.</summary>
    private static readonly TimeSpan HandshakeTime = TimeSpan.FromSeconds(15);

    /// <summary>Time after which a quiet connection is closed.</summary>
    private static readonly TimeSpan QuietTime = TimeSpan.FromMinutes(10);

    /// <summary>Time in which a client has to accept an answer.</summary>
    private static readonly TimeSpan AnswerTime = TimeSpan.FromMinutes(1);

    /// <summary>What the connections of the server share.</summary>
    private readonly LinkHostContext _context;

    /// <summary>Accepted connection.</summary>
    private readonly Socket _socket;

    /// <summary>Network address of the client.</summary>
    private readonly string _address;

    /// <summary>Closes this connection.</summary>
    private readonly CancellationTokenSource _closing;

    /// <summary>Signaled when the whole server stops.</summary>
    private readonly CancellationToken _stopping;

    /// <summary>Whether the access of the client was withdrawn while it was connected.</summary>
    private volatile bool _isRevoked;

    /// <summary>Whether the client went away while its operation was running.</summary>
    private volatile bool _hasLeft;

    /// <summary>Whether this connection has upgraded to live requests.</summary>
    private volatile bool _isReactive;

    /// <summary>Client, or null before it has proved its identity and after the connection was closed.</summary>
    private volatile SharedClient? _client;

    /// <summary>Initializes a new instance of the <see cref="LinkConversation"/> class.</summary>
    /// <param name="context">What the connections of the server share.</param>
    /// <param name="socket">Accepted connection, owned by the conversation.</param>
    /// <param name="stopping">Signaled when the server stops.</param>
    /// <exception cref="SocketException">The client has broken the connection already.</exception>
    internal LinkConversation(LinkHostContext context, Socket socket, CancellationToken stopping)
    {
        _context = context;
        _socket = socket;
        _stopping = stopping;
        _address = (socket.RemoteEndPoint as IPEndPoint)?.Address is not { } address ? string.Empty : (address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address).ToString();
        socket.NoDelay = true;
        _closing = CancellationTokenSource.CreateLinkedTokenSource(stopping);
    }

    /// <summary>Gets the client, or null before it has proved its identity and after the connection was closed.</summary>
    internal SharedClient? Client => _client;

    /// <inheritdoc/>
    public void Dispose()
    {
        _client = null;
        _socket.Dispose();
        _closing.Dispose();
    }

    /// <summary>Closes the connection when its client may no longer use the database.</summary>
    /// <param name="rules">New rules.</param>
    internal void Recheck(LinkRules rules)
    {
        if (_client is not { } client || (!_isReactive && rules.Client(client.Fingerprint) is not null))
        {
            return;
        }

        _isRevoked = true;
        _ = _closing.CancelAsync();
    }

    /// <summary>Serves the client until it leaves. Failures are recorded and never thrown.</summary>
    /// <param name="connected">Called after the client has proved its identity.</param>
    /// <returns>Completion of the conversation.</returns>
    internal async Task RunAsync(Action connected)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            _closing.CancelAfter(HandshakeTime);
            var accepted = await DatabaseLinkTls.AcceptAsync(
                new NetworkStream(_socket, false),
                _context.Certificate,
                _context.Authorities,
                X509RevocationMode.NoCheck,
                _closing.Token).ConfigureAwait(false);

            // .NET does not dispose a remote certificate that was read. This order releases it after the stream.
            using var certificate = accepted.RemoteCertificate!;
            await using var stream = accepted;
            var fingerprint = LinkFingerprint.Of(certificate);
            _client = _context.Rules.Client(fingerprint);
            if (_client is null)
            {
                Record(string.Empty, null, started, Unknown, fingerprint);
                return;
            }

            connected();
            await ServeAsync(stream).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            RecordEnd(error, started);
        }
    }

    /// <summary>Selects a message for a connection that failed before the first request.</summary>
    /// <param name="error">Failure.</param>
    /// <returns>Plain message.</returns>
    private static string Explain(Exception error) => error switch
    {
        AuthenticationException => "Refused: the certificate is missing, expired or comes from another authority",
        OperationCanceledException => "Refused: no certificate was shown in time",
        _ => $"Refused: {ErrorText.For(error)}",
    };

    /// <summary>Finds out whether the client has gone instead of asking again.</summary>
    /// <param name="next">Next request.</param>
    /// <returns>Whether no request will come.</returns>
    private static async Task<bool> HasLeftAsync(Task<string?> next)
    {
        try
        {
            return await next.ConfigureAwait(false) is null;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or OperationCanceledException or ObjectDisposedException)
        {
            return true;
        }
    }

    /// <summary>Records why a connection ended, unless that is ordinary.</summary>
    /// <param name="error">Reason.</param>
    /// <param name="started">Start of the connection.</param>
    private void RecordEnd(Exception error, long started)
    {
        if (_stopping.IsCancellationRequested || _isRevoked)
        {
            return;
        }

        if (_client is null)
        {
            Record(string.Empty, null, started, Explain(error), string.Empty);
        }
        else if (error is InvalidDataException)
        {
            Record(string.Empty, null, started, ErrorText.For(error), string.Empty);
        }

        // Other errors here mean that the client went away between two requests, or was quiet for a long time.
    }

    /// <summary>Answers requests until the client closes the connection or an operation fails.</summary>
    /// <param name="stream">Encrypted connection.</param>
    /// <returns>Completion of the conversation.</returns>
    private async Task ServeAsync(SslStream stream)
    {
        _closing.CancelAfter(QuietTime);
        var next = LinkProtocol.ReadAsync(stream, _closing.Token);
        try
        {
            while (await next.ConfigureAwait(false) is { } name)
            {
                _closing.CancelAfter(Timeout.InfiniteTimeSpan);

                if (name == LinkProtocol.SubscribeOperation && _context.Session is NativeSession)
                {
                    _isReactive = true;
                    await DatabaseLinkServer.ServeReactiveAsync(stream, CheckAsync, ExecuteReactiveAsync, WatchReactiveAsync, _closing.Token).ConfigureAwait(false);
                    return;
                }

                // Waiting for the next request at once also shows when the client leaves while its operation is running.
                next = LinkProtocol.ReadAsync(stream, _closing.Token);
                if (!await AnswerAsync(stream, name, next).ConfigureAwait(false))
                {
                    return;
                }

                _closing.CancelAfter(QuietTime);
            }
        }
        finally
        {
            await _closing.CancelAsync().ConfigureAwait(false);
            _ = await HasLeftAsync(next).ConfigureAwait(false);
        }
    }

    /// <summary>Answers one request.</summary>
    /// <param name="stream">Encrypted connection.</param>
    /// <param name="name">Requested operation.</param>
    /// <param name="next">Next request, which ends when the client leaves.</param>
    /// <returns>Whether the client can ask again. A failed operation ends the connection, as the protocol requires.</returns>
    private async Task<bool> AnswerAsync(Stream stream, string name, Task<string?> next)
    {
        var started = Stopwatch.GetTimestamp();
        var rules = _context.Rules;
        if (rules.Client(_client!.Fingerprint) is not { } client)
        {
            // New rules apply before their connections are closed. A withdrawn client must not take this moment for a missing permission.
            _isRevoked = true;
            Record(name, null, started, Unknown, string.Empty);
            return false;
        }

        var operation = rules.Operation(name);
        if (name != LinkProtocol.ListOperation && (operation is null || !client.CanRun(name)))
        {
            Record(name, null, started, operation is null ? "Denied: not shared" : "Denied: not allowed for this client", string.Empty);
            _closing.CancelAfter(AnswerTime);
            await LinkProtocol.DenyAsync(stream, _closing.Token).ConfigureAwait(false);
            return true;
        }

        LinkAnswer? answer = null;
        try
        {
            answer = operation is null ? await ListAsync(rules, client).ConfigureAwait(false) : await ExecuteAsync(operation, next).ConfigureAwait(false);
            _closing.CancelAfter(AnswerTime);
            await LinkProtocol.AnswerAsync(stream, answer.Data, _closing.Token).ConfigureAwait(false);
            Record(name, answer.Rows, started, answer.IsLimited ? $"First {StatusText.Rows(answer.Rows)}, the limit of this operation" : Done, null);
            return true;
        }
        catch (Exception error)
        {
            // A command that was completed has changed the data, although its client does not know.
            Record(name, answer?.Rows, started, answer is null ? $"Failed: {Reason(error, operation)}" : Unanswered, string.Empty);
            return false;
        }
    }

    /// <summary>Runs an operation and stops it when the client leaves, so that nobody else waits for it.</summary>
    /// <param name="operation">Operation.</param>
    /// <param name="next">Next request, which ends when the client leaves.</param>
    /// <returns>The answer.</returns>
    private async Task<LinkAnswer> ExecuteAsync(SharedOperation operation, Task<string?> next)
    {
        // The database can compute for a long time without giving its thread back, which would hide that the client has left.
        var running = Task.Run(() => RunAsync(operation));
        var leaving = HasLeftAsync(next);
        if (await Task.WhenAny(running, leaving).ConfigureAwait(false) == leaving && await leaving.ConfigureAwait(false))
        {
            _hasLeft = true;
            await _closing.CancelAsync().ConfigureAwait(false);
        }

        return await running.ConfigureAwait(false);
    }

    /// <summary>Runs an operation within its time limit, after others when the computer is busy.</summary>
    /// <param name="operation">Operation.</param>
    /// <returns>The answer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Task<LinkAnswer> RunAsync(SharedOperation operation) => RunAsync(operation, _closing.Token);

    /// <summary>Runs an ordinary request with its caller's lifetime.</summary>
    /// <param name="operation">Fixed shared operation.</param>
    /// <param name="cancellationToken">Stops the execution.</param>
    /// <returns>The bounded answer.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Task<LinkAnswer> RunAsync(SharedOperation operation, CancellationToken cancellationToken) =>
        LimitAsync(operation, token => LinkRunner.RunAsync(_context.Session, operation, token), cancellationToken);

    /// <summary>Runs one evaluation within its time limit and the host concurrency limit.</summary>
    /// <typeparam name="T">Outcome.</typeparam>
    /// <param name="operation">Fixed shared operation.</param>
    /// <param name="evaluate">Runs the operation.</param>
    /// <param name="cancellationToken">Stops the execution.</param>
    /// <returns>The outcome.</returns>
    private async Task<T> LimitAsync<T>(SharedOperation operation, Func<CancellationToken, Task<T>> evaluate, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await _context.Running.WaitAsync(limit.Token).ConfigureAwait(false);
        try
        {
            limit.CancelAfter(TimeSpan.FromSeconds(operation.Seconds));
            return await evaluate(limit.Token).ConfigureAwait(false);
        }
        finally
        {
            _ = _context.Running.Release();
        }
    }

    /// <summary>Lists operations and the optional upgrade capability.</summary>
    /// <param name="rules">Current sharing rules.</param>
    /// <param name="client">Authenticated client.</param>
    /// <returns>Operation discovery rows.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Task<LinkAnswer> ListAsync(LinkRules rules, SharedClient client) => LinkRunner.ListAsync(rules.For(client), _context.Session as NativeSession);

    /// <summary>Checks a multiplexed request and records a denial, as for an ordinary request.</summary>
    /// <param name="name">Requested operation.</param>
    /// <param name="subscription">Whether the request observes future results.</param>
    /// <param name="cancellationToken">Stops authorization.</param>
    /// <returns>Whether the current grants allow the request.</returns>
    private ValueTask<bool> CheckAsync(string name, bool subscription, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var isAllowed = Allows(_context.Rules, name, subscription);
        if (!isAllowed)
        {
            Record(name, null, Stopwatch.GetTimestamp(), _context.Rules.Operation(name) is null ? "Denied: not shared" : "Denied: not allowed for this client", string.Empty);
        }

        return ValueTask.FromResult(isAllowed);
    }

    /// <summary>Checks the certificate grants for one multiplexed request.</summary>
    /// <param name="rules">Rules that apply to the request.</param>
    /// <param name="name">Requested operation.</param>
    /// <param name="subscription">Whether the request observes future results.</param>
    /// <returns>Whether the rules allow the request. Only queries can be observed.</returns>
    private bool Allows(LinkRules rules, string name, bool subscription)
    {
        if (rules.Client(_client!.Fingerprint) is not { } client)
        {
            return false;
        }

        return name == LinkProtocol.ListOperation
            ? !subscription
            : rules.Operation(name) is { } operation && client.CanRun(name) && !(subscription && operation.IsCommand);
    }

    /// <summary>Executes a named request on the upgraded connection and records its outcome.</summary>
    /// <param name="name">Requested operation.</param>
    /// <param name="cancellationToken">Stops the execution.</param>
    /// <returns>JSON rows or command result.</returns>
    /// <exception cref="UnauthorizedAccessException">The current client cannot run this operation.</exception>
    private async Task<byte[]> ExecuteReactiveAsync(string name, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var rules = _context.Rules;
        var operation = rules.Operation(name);
        try
        {
            // The rules can have changed after the check of the session.
            if (!Allows(rules, name, false))
            {
                throw new UnauthorizedAccessException(Outdated);
            }

            var answer = operation is null
                ? await ListAsync(rules, rules.Client(_client!.Fingerprint)!).ConfigureAwait(false)
                : await RunAsync(operation, cancellationToken).ConfigureAwait(false);
            Record(name, answer.Rows, started, answer.IsLimited ? $"First {StatusText.Rows(answer.Rows)}, the limit of this operation" : Done, null);
            return answer.Data.ToArray();
        }
        catch (Exception error)
        {
            Record(name, null, started, $"Failed: {Reason(error, operation)}", string.Empty);
            throw;
        }
    }

    /// <summary>Shares a fixed query only with watchers having the same certificate and grants.</summary>
    /// <param name="name">Named query.</param>
    /// <param name="cancellationToken">Stops this watcher.</param>
    /// <returns>Committed query snapshots.</returns>
    /// <exception cref="UnauthorizedAccessException">The client grants or sharing rules no longer allow this query.</exception>
    /// <exception cref="NotSupportedException">The query reads an attached database.</exception>
    private IAsyncEnumerable<DatabaseLinkUpdate> WatchReactiveAsync(string name, CancellationToken cancellationToken)
    {
        var grants = _context.Grants;
        if (!Allows(grants.Rules, name, true))
        {
            throw new UnauthorizedAccessException(Outdated);
        }

        var operation = grants.Rules.Operation(name)!;
        var session = (NativeSession)_context.Session;
        if (LinkRunner.LiveProblem(session, operation.Sql) is { } problem)
        {
            // The client learns only that the request failed, so the owner has to see the reason.
            Record(name, null, Stopwatch.GetTimestamp(), $"Failed: {problem}", string.Empty);
            throw new NotSupportedException(problem);
        }

        Record(name, null, Stopwatch.GetTimestamp(), "Subscribed", null);
        return grants.Subscriptions.WatchAsync(
            $"{_client!.Fingerprint}:{name}",
            token => LinkObservation.WatchAsync(
                session,
                evaluationToken => ReferenceEquals(grants, _context.Grants)
                    ? LimitAsync(operation, limited => LinkRunner.ObserveAsync(session, operation, limited), evaluationToken)
                    : throw new UnauthorizedAccessException(Outdated),
                token),
            cancellationToken);
    }

    /// <summary>Selects the reason of a failure.</summary>
    /// <param name="error">Failure.</param>
    /// <param name="operation">Operation, or null for the list.</param>
    /// <returns>Plain message.</returns>
    private string Reason(Exception error, SharedOperation? operation) => error switch
    {
        _ when _isRevoked => "the access was withdrawn while it was running",
        _ when _stopping.IsCancellationRequested => "sharing was stopped while it was running",
        _ when _hasLeft => Left,
        OperationCanceledException when !_closing.IsCancellationRequested => $"it took longer than the limit of {StatusText.Count(operation?.Seconds ?? 0, "second")}",
        IOException or OperationCanceledException => Left,
        _ => ErrorText.For(error),
    };

    /// <summary>Adds an entry to the activity.</summary>
    /// <param name="operation">Requested name, or an empty string.</param>
    /// <param name="rows">Rows, or null.</param>
    /// <param name="started">Start.</param>
    /// <param name="result">Outcome.</param>
    /// <param name="problem">Null when the client got its answer. Otherwise the fingerprint of an unknown client, or an empty string.</param>
    private void Record(string operation, long? rows, long started, string result, string? problem)
    {
        var elapsed = Stopwatch.GetElapsedTime(started);
        var name = _client?.Name ?? (string.IsNullOrEmpty(problem) ? "Unknown" : $"Unknown ({LinkFingerprint.Short(problem)})");
        _context.Activity.Add(new(TimeProvider.System.GetLocalNow() - elapsed, name, _address, operation, rows, elapsed, result, problem is not null) { Fingerprint = _client?.Fingerprint });
    }
}
