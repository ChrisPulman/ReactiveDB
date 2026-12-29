// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Channels;

namespace ReactiveDB.TwoComputers;

/// <summary>Real peer acceptance checks for named and reactive database links.</summary>
internal static class LinkCases
{
    /// <summary>The registered counter mutation name.</summary>
    private const string IncrementOperation = "increment";

    /// <summary>The counter row after its first increment.</summary>
    private const string FirstRow = "[{\"id\":1,\"value\":1}]";

    /// <summary>The listener-readiness coordination message.</summary>
    private const string ReadyBarrier = "ready";

    /// <summary>The first length exceeding the V1 body limit.</summary>
    private const int InvalidFrameLength = 1_048_577;

    /// <summary>The number of independent sessions in the ordinary protocol scenario.</summary>
    private const int V1SessionCount = 9;

    /// <summary>The number of serial writes used for snapshot ordering.</summary>
    private const int SerialCommandCount = 6;

    /// <summary>The number of concurrent writes used for response correlation.</summary>
    private const int ParallelCommandCount = 4;

    /// <summary>The committed value after serial and parallel writes.</summary>
    private const int TotalCommandCount = SerialCommandCount + ParallelCommandCount;

    /// <summary>The state installed while the listener is unavailable.</summary>
    private const int OutageValue = 7;

    /// <summary>The minimum time the listener stays closed in the recovery case.</summary>
    private static readonly TimeSpan OutageDuration = TimeSpan.FromSeconds(2);

    /// <summary>Registers the peer link acceptance scenarios.</summary>
    /// <param name="cases">The acceptance scenarios to extend.</param>
    internal static void Register(List<AcceptanceCase> cases)
    {
        cases.Add(new("1 V1 mutual TLS and session isolation", OrdinaryHost, OrdinaryCheck));
        cases.Add(new("1 V1 default deny", DefaultDenyHost, DefaultDenyCheck));
        foreach (var file in new[] { false, true })
        {
            var persistent = file;
            cases.Add(new(
                $"2 Reactive subscriptions ({(file ? "DatabaseFile" : "Database")})",
                (context, token) => ReactiveHost(context, persistent, token),
                ReactiveCheck));
        }

        cases.Add(new("3 Same-port reconnect and uncertain command", ReconnectHost, ReconnectCheck));
        cases.Add(new("4 Remote ws policy", PlainWebSocketHost, PlainWebSocketCheck));
        cases.Add(new("4 Remote wss private trust", SecureWebSocketHost, SecureWebSocketCheck));
    }

    /// <summary>Opens a fresh mutually authenticated peer link.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="reactive">Whether to negotiate reactive V1.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <param name="target">An optional expected TLS server name.</param>
    /// <param name="certificate">An optional client identity override.</param>
    /// <returns>The operation result or completion.</returns>
    internal static async Task<DatabaseLinkClient> Connect(CaseContext context, bool reactive, CancellationToken token, string? target = null, X509Certificate2? certificate = null)
    {
        var socket = new TcpClient();
        try
        {
            await socket.ConnectAsync(context.Control.RemoteIpAddress, context.Port, token);
            return reactive
                ? await DatabaseLinkClient.ConnectReactiveAsync(
                    socket.GetStream(),
                    target ?? context.PeerDnsName,
                    certificate ?? context.ClientCertificate,
                    [context.PeerServerCertificate],
                    context.RevocationMode,
                    token)
                : await DatabaseLinkClient.ConnectAsync(
                    socket.GetStream(),
                    target ?? context.PeerDnsName,
                    certificate ?? context.ClientCertificate,
                    [context.PeerServerCertificate],
                    context.RevocationMode,
                    token);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    /// <summary>Listens for the plain WebSocket that a client must never open.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> PlainWebSocketHost(CaseContext context, CancellationToken token)
    {
        using var listener = new TcpListener(context.BindAddress, context.Port);
        listener.Start();
        await context.Control.SendAsync(ReadyBarrier, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "refused", "Plain WebSocket refusal barrier missing.");
        Require(!listener.Pending(), "A client that must refuse remote ws connected to the host.");

        // The listener itself works, so the silence before was the decision of the client.
        await context.Control.SendAsync("probe", token);
        using var probe = await listener.AcceptTcpClientAsync(token);
        Require(await context.Control.ReceiveAsync<string>(token) == "done", "Plain WebSocket completion barrier missing.");
        return "The listener was reachable, and no connection arrived for a remote ws address.";
    }

    /// <summary>Proves that the client refuses a remote plain WebSocket before it connects, also with the loopback option.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> PlainWebSocketCheck(CaseContext context, CancellationToken token)
    {
        Require(await context.Control.ReceiveAsync<string>(token) == ReadyBarrier, "Plain WebSocket listener readiness missing.");

        // In a development run the peer is called localhost, for which ws is allowed. The name of the machine is not.
        var name = new Uri($"ws://{context.PeerDnsName}").IsLoopback ? Environment.MachineName : context.PeerDnsName;
        var address = new Uri($"ws://{name}:{context.Port}/link");
        await Expect<ArgumentException>(() => DatabaseLinkClient.ConnectWebSocketAsync(address, token), "The client accepted a remote ws address.");
        await Expect<ArgumentException>(() => DatabaseLinkClient.ConnectWebSocketAsync(address, true, token), "The loopback option allowed a remote ws address.");
        await Expect<ArgumentException>(
            () => DatabaseLinkClient.ConnectWebSocketAsync(address, context.ClientCertificate, [context.PeerServerCertificate], context.RevocationMode, token),
            "The certificate options allowed a remote ws address.");
        await context.Control.SendAsync("refused", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "probe", "Host did not confirm that no connection arrived.");
        using var probe = new TcpClient();
        await probe.ConnectAsync(context.Control.RemoteIpAddress, context.Port, token);
        await context.Control.SendAsync("done", token);
        return $"ws://{name} was refused before any connection, also with the loopback option and with certificates.";
    }

    /// <summary>Hosts reactive links behind real HTTPS upgrades with isolated certificates.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> SecureWebSocketHost(CaseContext context, CancellationToken token)
    {
        await using var data = await Data.Create(context, false, token);
        await using var host = new PeerHost(context, data.Endpoint(context, static () => true), true);
        host.Start(token);
        var version = data.Version;
        await context.Control.SendAsync(ReadyBarrier, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "done", "Secure WebSocket completion barrier missing.");
        Require(data.Version - version == 1, $"The host observed {data.Version - version} commits over wss. Expected one.");
        return $"Accepted {host.Accepted} wss connections; one command committed; the principal was the fingerprint of the client certificate.";
    }

    /// <summary>Checks operations, live results and rejected identities over wss without any change of the platform trust.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> SecureWebSocketCheck(CaseContext context, CancellationToken token)
    {
        Require(await context.Control.ReceiveAsync<string>(token) == ReadyBarrier, "Secure WebSocket listener readiness missing.");
        var address = new Uri($"wss://{context.PeerDnsName}:{context.Port}/link");
        await using (var link = await DatabaseLinkClient.ConnectWebSocketAsync(address, context.ClientCertificate, [context.PeerServerCertificate], context.RevocationMode, token))
        {
            await using var watch = link.WatchQueryAsync("read", token).GetAsyncEnumerator(token);
            await Next(watch, 0, token);
            Require(Text(await link.ExecuteAsync(IncrementOperation, token)) == "1", "The wss command did not affect exactly one row.");
            await Next(watch, 1, token);
            Require(Text(await link.ExecuteAsync("read", token)) == FirstRow, "The wss query did not observe its committed write.");
            await Expect<UnauthorizedAccessException>(() => link.ExecuteAsync("denied", token), "A denied operation was accepted over wss.");
        }

        await Expect<WebSocketException>(
            () => DatabaseLinkClient.ConnectWebSocketAsync(address, context.ClientCertificate, [context.ServerCertificate], context.RevocationMode, token),
            "wss accepted a server from another authority.");
        var numeric = new UriBuilder(address) { Host = context.Control.RemoteIpAddress.ToString() }.Uri;
        await Expect<WebSocketException>(
            () => DatabaseLinkClient.ConnectWebSocketAsync(numeric, context.ClientCertificate, [context.PeerServerCertificate], context.RevocationMode, token),
            "wss accepted an address that is not in the server certificate.");
        using var untrusted = Certificates.CreateUntrustedClient(context.LocalDnsName, TimeProvider.System);
        await ExpectPeerRejection(
            async () =>
            {
                await using var stranger = await DatabaseLinkClient.ConnectWebSocketAsync(address, untrusted, [context.PeerServerCertificate], context.RevocationMode, token);
                _ = await stranger.ExecuteAsync("read", token);
            },
            "wss accepted an untrusted client certificate.");
        await context.Control.SendAsync("done", token);
        return "Real wss with private trust and a client certificate: query, command, live results and denied operation; wrong authority, wrong name and unknown client were rejected.";
    }

    /// <summary>Hosts a default-denied endpoint and verifies no mutation committed.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> DefaultDenyHost(CaseContext context, CancellationToken token)
    {
        var database = new Database();
        var endpoint = new DatabaseLinkServer(
            database,
            new Dictionary<string, string> { ["read"] = "SELECT 1 AS value" },
            new Dictionary<string, string> { [IncrementOperation] = "CREATE TABLE forbidden_default (id INTEGER)" });
        await using var host = new PeerHost(context, endpoint);
        host.Start(token);
        await context.Control.SendAsync(ReadyBarrier, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "done", "Default-deny completion barrier missing.");
        Require(database.Current.Version == 0, "A default-denied mutation changed the database version.");
        return "No authorization callback: registered query and command denied; database version remained zero.";
    }

    /// <summary>Checks registered operations are denied without an authorization callback.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> DefaultDenyCheck(CaseContext context, CancellationToken token)
    {
        Require(await context.Control.ReceiveAsync<string>(token) == ReadyBarrier, "Default-deny listener readiness missing.");
        foreach (var operation in new[] { "read", IncrementOperation })
        {
            await using var link = await Connect(context, false, token);
            await Expect<UnauthorizedAccessException>(() => link.ExecuteAsync(operation, token), $"Default-deny endpoint accepted {operation}.");
        }

        await context.Control.SendAsync("done", token);
        return "Both registered operations denied over authenticated peer connections without an authorization callback.";
    }

    /// <summary>Hosts independent authenticated V1 sessions.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> OrdinaryHost(CaseContext context, CancellationToken token)
    {
        await using var data = await Data.Create(context, false, token);
        await using var host = new PeerHost(context, data.Endpoint(context, static () => true));
        host.Start(token);
        await context.Control.SendAsync(ReadyBarrier, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "done", "V1 checker did not finish its expected sequence.");
        Require(host.Accepted >= V1SessionCount, $"Expected at least nine independent V1 sessions; accepted {host.Accepted}.");
        return $"Accepted {host.Accepted} real peer sessions; rejected sessions remained isolated from the listener.";
    }

    /// <summary>Checks V1 operations and rejection isolation over real peer sessions.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> OrdinaryCheck(CaseContext context, CancellationToken token)
    {
        Require(await context.Control.ReceiveAsync<string>(token) == ReadyBarrier, "V1 listener readiness missing.");
        await using (var link = await Connect(context, false, token))
        {
            Require(Text(await link.ExecuteAsync(IncrementOperation, token)) == "1", "V1 mutation affected-row count was not 1.");
            Require(Text(await link.ExecuteAsync("read", token)) == FirstRow, "V1 read did not observe its committed write.");
        }

        await using (var denied = await Connect(context, false, token))
        {
            await Expect<UnauthorizedAccessException>(() => denied.ExecuteAsync("denied", token), "Registered denied operation was accepted.");
        }

        await using (var unknown = await Connect(context, false, token))
        {
            await Expect<UnauthorizedAccessException>(() => unknown.ExecuteAsync("unknown", token), "Unknown operation was accepted.");
        }

        await using (var deniedCommand = await Connect(context, false, token))
        {
            await Expect<UnauthorizedAccessException>(() => deniedCommand.ExecuteAsync("forbidden", token), "Registered denied mutation was accepted.");
        }

        await Expect<AuthenticationException>(
            async () =>
            {
                await using var wrongName = await Connect(context, false, token, "wrong-name.invalid");
            },
            "TLS accepted an incorrect server name.");

        using var untrustedClient = Certificates.CreateUntrustedClient(context.LocalDnsName, TimeProvider.System);
        await ExpectPeerRejection(
            async () =>
            {
                await using var wrongCertificate = await Connect(context, false, token, certificate: untrustedClient);
                _ = await wrongCertificate.ExecuteAsync("read", token);
            },
            "TLS accepted an untrusted client certificate.");

        await Malformed(context, 0, token);
        await Malformed(context, InvalidFrameLength, token);
        await using (var surviving = await Connect(context, false, token))
        {
            Require(Text(await surviving.ExecuteAsync("read", token)) == FirstRow, "Listener failed after malformed/oversized sessions.");
        }

        await context.Control.SendAsync("done", token);
        return "Real peer mTLS query/write, denied/unknown names, wrong DNS/client identity, malformed/oversized length rejection, and subsequent healthy session passed.";
    }

    /// <summary>Sends an invalid ordinary frame length and requires session termination.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="length">The intentionally invalid frame body length.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task Malformed(CaseContext context, int length, CancellationToken token)
    {
        using var socket = new TcpClient();
        await socket.ConnectAsync(context.Control.RemoteIpAddress, context.Port, token);
        await using var ssl = new SslStream(socket.GetStream());
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = context.RevocationMode };
        _ = policy.CustomTrustStore.Add(context.PeerServerCertificate);
        await ssl.AuthenticateAsClientAsync(
            new SslClientAuthenticationOptions
            {
                TargetHost = context.PeerDnsName,
                ClientCertificates = [context.ClientCertificate],
                CertificateChainPolicy = policy,
                EnabledSslProtocols = SslProtocols.None,
            },
            token);
        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, length);
        await ssl.WriteAsync(header, token);
        var closed = false;
        try
        {
            closed = await ssl.ReadAsync(new byte[1], token) == 0;
        }
        catch (IOException)
        {
            closed = true;
        }

        Require(closed, $"Server returned application data for invalid body length {length}.");
    }

    /// <summary>Hosts reactive subscriptions and withdraws read authorization at the barrier.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="file">Whether to use persistent storage.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> ReactiveHost(CaseContext context, bool file, CancellationToken token)
    {
        await using var data = await Data.Create(context, file, token);
        var allowed = 1;
        await using var host = new PeerHost(context, data.Endpoint(context, () => Volatile.Read(ref allowed) == 1));
        host.Start(token);
        await context.Control.SendAsync(ReadyBarrier, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "revoke", "Reactive revoke barrier missing.");
        _ = Interlocked.Exchange(ref allowed, 0);
        await context.Control.SendAsync("revoked", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "done", "Reactive completion barrier missing.");
        return $"{(file ? "DatabaseFile" : "Database")}: shared endpoint accepted {host.Accepted} independent sessions; per-publication authorization revoked.";
    }

    /// <summary>Checks independent watches, ordered snapshots, cancellation and revocation.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> ReactiveCheck(CaseContext context, CancellationToken token)
    {
        Require(await context.Control.ReceiveAsync<string>(token) == ReadyBarrier, "Reactive listener readiness missing.");
        await using var first = await Connect(context, true, token);
        await using var second = await Connect(context, true, token);
        await using var watch = first.WatchQueryAsync("read", token).GetAsyncEnumerator(token);
        await using var parallel = first.WatchQueryAsync("read", token).GetAsyncEnumerator(token);
        await using var slow = second.WatchQueryAsync("read", token).GetAsyncEnumerator(token);
        await Next(watch, 0, token);
        await Next(parallel, 0, token);
        await Next(slow, 0, token);
        var version = watch.Current.Version;
        Require(parallel.Current.Version == version && slow.Current.Version == version, "Initial peer snapshots disagree on committed version.");
        for (var value = 1; value <= SerialCommandCount; value++)
        {
            Require(Text(await first.ExecuteAsync(IncrementOperation, token)) == "1", $"Reactive mutation {value} did not affect exactly one row.");
            await Next(watch, value, token);
            await Next(parallel, value, token);
            Require(watch.Current.Version > version, $"Reactive version did not increase after mutation {value}.");
            Require(parallel.Current.Version == watch.Current.Version, "Parallel watches disagree after a committed mutation.");
            version = watch.Current.Version;
        }

        // A delayed consumer may see a queued intermediate version. It must converge, without regressions.
        var slowVersion = slow.Current.Version;
        while (Value(slow.Current) != SerialCommandCount)
        {
            Require(await slow.MoveNextAsync().AsTask().WaitAsync(token), "Delayed peer watch ended before the latest committed state.");
            Require(slow.Current.Version >= slowVersion, "Delayed watch regressed in version.");
            slowVersion = slow.Current.Version;
        }

        await CheckCancellation(first, token);

        // Concurrent callers share a session; execute replies remain correlated and all writes commit.
        var commands = new Task<byte[]>[ParallelCommandCount];
        for (var index = 0; index < commands.Length; index++)
        {
            commands[index] = first.ExecuteAsync(IncrementOperation, token);
        }

        var replies = await Task.WhenAll(commands);
        foreach (var reply in replies)
        {
            Require(Text(reply) == "1", "Parallel command replies were mismatched.");
        }
        while (Value(watch.Current) != TotalCommandCount)
        {
            Require(await watch.MoveNextAsync().AsTask().WaitAsync(token), "Surviving watch ended after another watch was canceled.");
            Require(watch.Current.Version > version, "Surviving watch regressed after parallel commands.");
            version = watch.Current.Version;
        }

        await context.Control.SendAsync("revoke", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "revoked", "Host did not acknowledge permission withdrawal.");
        _ = await first.ExecuteAsync(IncrementOperation, token); // Commands remain separately authorized.
        await Expect<UnauthorizedAccessException>(async () => { _ = await watch.MoveNextAsync(); }, "Revoked watch received an unauthorized publication.");
        await Expect<UnauthorizedAccessException>(() => second.ExecuteAsync("read", token), "Revoked query remained callable on another client.");
        Require(Text(await first.ExecuteAsync(IncrementOperation, token)) == "1", "Revoked subscription terminated the independently authorized command channel.");
        await context.Control.SendAsync("done", token);
        return "Initial/versioned full snapshots, two watches on one link, two clients, delayed convergence, concurrent commands, watch cancellation, revocation and surviving command channel passed.";
    }

    /// <summary>Cancels one subscription while preserving the shared command connection.</summary>
    /// <param name="first">The shared reactive client.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The cancellation verification completion.</returns>
    private static async Task CheckCancellation(DatabaseLinkClient first, CancellationToken token)
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(token);
        await using var canceled = first.WatchQueryAsync("read", cancel.Token).GetAsyncEnumerator(cancel.Token);
        await Next(canceled, SerialCommandCount, token);
        var waiting = canceled.MoveNextAsync().AsTask();
        await cancel.CancelAsync();
        await Expect<OperationCanceledException>(async () => { _ = await waiting; }, "Canceling one watch did not terminate its pending read.");
    }

    /// <summary>Controls listener loss, same-port recovery and a committed reply fault.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> ReconnectHost(CaseContext context, CancellationToken token)
    {
        await using var data = await Data.Create(context, false, token);
        await using var host = new PeerHost(context, data.Endpoint(context, static () => true));
        host.Start(token);
        await context.Control.SendAsync(ReadyBarrier, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "drop", "Reconnect drop barrier missing.");
        await host.Stop();
        await context.Control.SendAsync("offline", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "resume", "Reconnect restart barrier missing.");
        await Task.Delay(OutageDuration, token);
        await data.Execute("UPDATE peer_values SET value = 7 WHERE id = 1", token);
        host.Start(token);
        await context.Control.SendAsync("online", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "arm", "Lost-reply arm barrier missing.");
        var versionBeforeCommand = data.Version;
        host.BlockWrites();
        await context.Control.SendAsync("armed", token);
        await host.BlockedWrite.Task.WaitAsync(token);

        // The output gate is below TLS and was armed after negotiation. The first blocked
        // application response is the command's committed result; no reply reaches the peer.
        await host.Stop();
        host.Start(token);
        await context.Control.SendAsync("reply-lost", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "done", "Reconnect completion barrier missing.");
        var commits = data.Version - versionBeforeCommand;
        Require(commits == 1, $"The host observed {commits} commits after arming reply loss. Expected one.");
        context.Measurements["commandCommits"] = commits;
        return "Listener and active sockets stopped; same port reopened; post-commit TLS response withheld; host counted one commit.";
    }

    /// <summary>Checks reconnect state, subscription recovery and uncertain-command reconciliation.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task<string> ReconnectCheck(CaseContext context, CancellationToken token)
    {
        Require(await context.Control.ReceiveAsync<string>(token) == ReadyBarrier, "Reconnect listener readiness missing.");
        await using var link = new ReconnectingDatabaseLink(ct => Connect(context, true, ct));
        var states = new StateSink();
        using var subscription = link.ConnectionState.Subscribe(states);
        await using var watch = link.WatchQueryAsync("read", token).GetAsyncEnumerator(token);
        await Next(watch, 0, token);
        await states.Wait(DatabaseLinkConnectionState.Connected, token);
        await context.Control.SendAsync("drop", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "offline", "Host did not confirm listener/socket loss.");
        await states.Wait(DatabaseLinkConnectionState.Reconnecting, token);
        await context.Control.SendAsync("resume", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "online", "Host did not confirm same-port recovery.");
        await Next(watch, OutageValue, token);
        await states.Wait(DatabaseLinkConnectionState.Connected, token);

        // Close the restored watch before gating output so only the command can generate a frame.
        await watch.DisposeAsync();
        Require(Text(await link.ExecuteAsync("read", token)) == "[{\"id\":1,\"value\":7}]", "Pre-fault barrier did not drain the restored watch's unsubscribe.");
        await context.Control.SendAsync("arm", token);
        Require(await context.Control.ReceiveAsync<string>(token) == "armed", "Host did not arm deterministic reply loss.");
        var command = link.ExecuteAsync(IncrementOperation, token);
        Require(await context.Control.ReceiveAsync<string>(token) == "reply-lost", "Host did not confirm lost committed reply.");
        await Expect<IOException>(async () => { _ = await command; }, "Lost command reply did not report uncertain transport outcome.");
        Require(
            Text(await link.ExecuteAsync("read", token)) == "[{\"id\":1,\"value\":8}]",
            "Reconciliation found a missing or replayed command; expected value 8 exactly once.");
        await context.Control.SendAsync("done", token);
        return "Observed Connected/Reconnecting/Connected, restored watch with current outage state, "
            + "IOException after a withheld committed reply, and reconciliation showing one application of the command without automatic retry.";
    }

    /// <summary>Requires the next complete snapshot to contain the expected value.</summary>
    /// <param name="watch">The independent query subscription.</param>
    /// <param name="expected">The required observed value or state.</param>
    /// <param name="token">The operation cancellation token.</param>
    /// <returns>The operation result or completion.</returns>
    private static async Task Next(IAsyncEnumerator<QueryObservation> watch, long expected, CancellationToken token)
    {
        Require(await watch.MoveNextAsync().AsTask().WaitAsync(token), $"Watch ended before expected value {expected}.");
        Require(Value(watch.Current) == expected, $"Snapshot at version {watch.Current.Version}: expected value {expected}, actual {Value(watch.Current)}.");
    }

    /// <summary>Reads the counter from a complete single-row observation.</summary>
    /// <param name="observation">The full query observation.</param>
    /// <returns>The operation result or completion.</returns>
    private static long Value(QueryObservation observation)
    {
        Require(observation.Rows.Length == 1, $"Expected one full snapshot row, received {observation.Rows.Length}.");
        Require(Convert.ToInt64(observation.Rows[0]["id"], System.Globalization.CultureInfo.InvariantCulture) == 1, "Snapshot row key changed.");
        return Convert.ToInt64(observation.Rows[0]["value"], System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Decodes a UTF-8 operation response.</summary>
    /// <param name="bytes">The encoded operation response.</param>
    /// <returns>The operation result or completion.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Text(byte[] bytes) => Encoding.UTF8.GetString(bytes);

    /// <summary>Reports an acceptance failure with its exact diagnostic.</summary>
    /// <param name="condition">Whether the acceptance condition holds.</param>
    /// <param name="diagnostic">The exact failure diagnostic.</param>
    /// <exception cref="InvalidOperationException">The acceptance condition failed.</exception>
    private static void Require(bool condition, string diagnostic)
    {
        if (!condition)
        {
            throw new InvalidOperationException(diagnostic);
        }
    }

    /// <summary>Requires a particular exception type from an asynchronous operation.</summary>
    /// <typeparam name="T">The required exception type.</typeparam>
    /// <param name="action">The asynchronous operation to verify.</param>
    /// <param name="diagnostic">The exact failure diagnostic.</param>
    /// <returns>The operation result or completion.</returns>
    /// <exception cref="InvalidOperationException">The required exception did not occur.</exception>
    private static async Task Expect<T>(Func<Task> action, string diagnostic)
        where T : Exception
    {
        try
        {
            await action();
        }
        catch (T)
        {
            return;
        }

        throw new InvalidOperationException(diagnostic);
    }

    /// <summary>Requires transport or authentication rejection of an invalid peer.</summary>
    /// <param name="action">The asynchronous operation to verify.</param>
    /// <param name="diagnostic">The exact failure diagnostic.</param>
    /// <returns>The operation result or completion.</returns>
    /// <exception cref="InvalidOperationException">The invalid peer was accepted.</exception>
    private static async Task ExpectPeerRejection(Func<Task> action, string diagnostic)
    {
        try
        {
            await action();
        }
        catch (Exception error) when (error is AuthenticationException or IOException or WebSocketException)
        {
            return;
        }

        throw new InvalidOperationException(diagnostic);
    }

    /// <summary>Owns the in-memory or file-backed acceptance database.</summary>
    private sealed class Data : IAsyncDisposable
    {
        /// <summary>The parameterless named query allowlist.</summary>
        private static readonly IReadOnlyDictionary<string, string> Queries = new Dictionary<string, string>
        {
            ["read"] = "SELECT id, value FROM peer_values ORDER BY id",
            ["denied"] = "SELECT id FROM peer_values",
        };

        /// <summary>The parameterless named mutation allowlist.</summary>
        private static readonly IReadOnlyDictionary<string, string> Commands = new Dictionary<string, string>
        {
            [IncrementOperation] = "UPDATE peer_values SET value = value + 1 WHERE id = 1",
            ["forbidden"] = "UPDATE peer_values SET value = 999999 WHERE id = 1",
        };

        /// <summary>The optional in-memory database.</summary>
        private readonly Database? _memory;

        /// <summary>The optional file-backed database.</summary>
        private readonly DatabaseFile? _file;

        /// <summary>Initializes a new instance of the <see cref="Data"/> class.</summary>
        /// <param name="memory">The optional in-memory database.</param>
        /// <param name="file">Whether to use persistent storage.</param>
        private Data(Database? memory, DatabaseFile? file) => (_memory, _file) = (memory, file);

        /// <summary>Gets the last committed version on the host.</summary>
        public long Version => _file?.Current.Version ?? _memory!.Current.Version;

        /// <summary>Creates an isolated database with one counter row.</summary>
        /// <param name="context">The peer acceptance context.</param>
        /// <param name="persistent">Whether to create persistent storage.</param>
        /// <param name="token">The operation cancellation token.</param>
        /// <returns>The operation result or completion.</returns>
        public static async Task<Data> Create(CaseContext context, bool persistent, CancellationToken token)
        {
            var data = persistent
                ? new Data(null, await DatabaseFile.OpenAsync(Path.Combine(context.WorkDirectory, "peer-links.dbrx"), new(), token))
                : new Data(new Database(), null);
            await data.Execute("CREATE TABLE peer_values (id INTEGER PRIMARY KEY, value INTEGER)", token);
            await data.Execute("INSERT INTO peer_values VALUES (1, 0)", token);
            return data;
        }

        /// <summary>Executes a fixture statement on the selected database.</summary>
        /// <param name="sql">The fixture SQL statement.</param>
        /// <param name="token">The operation cancellation token.</param>
        /// <returns>The operation result or completion.</returns>
        public async Task Execute(string sql, CancellationToken token)
        {
            if (_file is not null)
            {
                _ = await _file.ExecuteSqlAsync(sql, token);
            }
            else
            {
                _ = await _memory!.ExecuteSqlAsync(sql, token);
            }
        }

        /// <summary>Creates the registered endpoint with independent read authorization.</summary>
        /// <param name="context">The peer acceptance context.</param>
        /// <param name="readAllowed">The current read-authorization decision.</param>
        /// <returns>The operation result or completion.</returns>
        public DatabaseLinkServer Endpoint(CaseContext context, Func<bool> readAllowed)
        {
            ValueTask<bool> Authorize(string identity, string operation, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                return ValueTask.FromResult(string.Equals(identity, context.PeerClientFingerprint, StringComparison.Ordinal)
                    && (operation == IncrementOperation || (operation == "read" && readAllowed())));
            }
            return _file is not null
                ? new DatabaseLinkServer(_file, Queries, Commands, Authorize, ["read"])
                : new DatabaseLinkServer(_memory!, Queries, Commands, Authorize, ["read"]);
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync()
        {
            if (_file is not null)
            {
                await _file.DisposeAsync();
            }
        }
    }

    /// <summary>Owns one bounded listener and all accepted sessions; restarting preserves the endpoint/database.</summary>
    /// <param name="context">The peer acceptance context.</param>
    /// <param name="endpoint">The shared database endpoint.</param>
    /// <param name="isWebSocket">Whether every connection starts with an HTTPS upgrade.</param>
    private sealed class PeerHost(CaseContext context, DatabaseLinkServer endpoint, bool isWebSocket = false) : IAsyncDisposable
    {
        /// <summary>Accepted sockets owned by the listener.</summary>
        private readonly ConcurrentBag<TcpClient> _clients = [];

        /// <summary>Accepted session completion tasks.</summary>
        private readonly ConcurrentBag<Task> _sessions = [];

        /// <summary>Output gates for currently accepted transports.</summary>
        private readonly ConcurrentBag<OutputGate> _gates = [];

        /// <summary>The listener bound to the acceptance data port.</summary>
        private TcpListener? _listener;

        /// <summary>Cancellation for the current listener generation.</summary>
        private CancellationTokenSource? _lifetime;

        /// <summary>The current accept loop.</summary>
        private Task? _accepting;

        /// <summary>The number of accepted sessions across listener generations.</summary>
        private int _accepted;

        /// <summary>Gets the number of accepted peer sessions.</summary>
        public int Accepted => Volatile.Read(ref _accepted);

        /// <summary>Gets the deterministic notification of a withheld TLS write.</summary>
        public TaskCompletionSource BlockedWrite { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <summary>Starts a new listener generation on the same data port.</summary>
        /// <param name="token">The operation cancellation token.</param>
        public void Start(CancellationToken token)
        {
            _lifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
            _listener = new(context.BindAddress, context.Port);
            _listener.Start();
            _accepting = Accept(_listener, _lifetime.Token);
        }

        /// <summary>Arms the existing sessions to withhold their next output.</summary>
        public void BlockWrites()
        {
            foreach (var gate in _gates)
            {
                gate.Block = true;
            }
        }

        /// <summary>Cancels and disposes the listener and all accepted sessions.</summary>
        /// <returns>The operation result or completion.</returns>
        public async Task Stop()
        {
            if (_lifetime is null)
            {
                return;
            }

            await _lifetime.CancelAsync();
            _listener?.Stop();
            _listener?.Dispose();
            _listener = null;
            while (_clients.TryTake(out var socket))
            {
                socket.Dispose();
            }

            if (_accepting is not null)
            {
                await _accepting;
            }

            await Task.WhenAll(_sessions.ToArray());
            _sessions.Clear();
            _gates.Clear();
            _lifetime.Dispose();
            _lifetime = null;
        }

        /// <inheritdoc/>
        public async ValueTask DisposeAsync() => await Stop();

        /// <summary>Accepts independent transports until this listener generation stops.</summary>
        /// <param name="listener">The active TCP listener.</param>
        /// <param name="token">The operation cancellation token.</param>
        /// <returns>The operation result or completion.</returns>
        private async Task Accept(TcpListener listener, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var socket = await listener.AcceptTcpClientAsync(token);
                    _clients.Add(socket);
                    _ = Interlocked.Increment(ref _accepted);
                    var gate = new OutputGate(socket.GetStream(), BlockedWrite);
                    _gates.Add(gate);
                    _sessions.Add(Serve(socket, gate, token));
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (SocketException) when (token.IsCancellationRequested)
            {
            }
        }

        /// <summary>Serves one authenticated peer session and isolates documented session endings.</summary>
        /// <param name="socket">The owned accepted socket.</param>
        /// <param name="stream">The owned duplex transport.</param>
        /// <param name="token">The operation cancellation token.</param>
        /// <returns>The operation result or completion.</returns>
        private async Task Serve(TcpClient socket, Stream stream, CancellationToken token)
        {
            using (socket)
            {
                try
                {
                    if (isWebSocket)
                    {
                        var (upgraded, principal, peer) = await WebSocketUpgrade.AcceptAsync(stream, context.ServerCertificate, [context.PeerClientCertificate], context.RevocationMode, token);
                        using (peer)
                        using (upgraded)
                        {
                            await endpoint.ServeWebSocketAsync(upgraded, principal, token);
                        }

                        return;
                    }

                    await endpoint.ServeAsync(stream, context.ServerCertificate, [context.PeerClientCertificate], context.RevocationMode, token);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or AuthenticationException or OperationCanceledException or ObjectDisposedException)
                {
                    // Every invalid peer has a separate transport; these documented session endings
                    // must never terminate the owning listener or another accepted peer.
                }
            }
        }
    }

    /// <summary>Delegates transport I/O while permitting deterministic output loss.</summary>
    /// <param name="inner">The owned underlying transport.</param>
    /// <param name="blocked">The withheld-write notification.</param>
    private sealed class OutputGate(Stream inner, TaskCompletionSource blocked) : Stream
    {
        /// <summary>Whether subsequent transport writes are withheld.</summary>
        private volatile bool _block;

        /// <summary>Gets or sets whether subsequent writes are withheld.</summary>
        public bool Block { get => _block; set => _block = value; }

        /// <inheritdoc/>
        public override bool CanRead => true;

        /// <inheritdoc/>
        public override bool CanSeek => false;

        /// <inheritdoc/>
        public override bool CanWrite => true;

        /// <inheritdoc/>
        public override long Length => throw new NotSupportedException();

        /// <inheritdoc/>
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        /// <inheritdoc/>
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => inner.ReadAsync(buffer, cancellationToken);

        /// <inheritdoc/>
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => inner.ReadAsync(buffer, offset, count, cancellationToken);

        /// <inheritdoc/>
        public override void Write(byte[] buffer, int offset, int count) => WriteAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

        /// <inheritdoc/>
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        /// <inheritdoc/>
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Block)
            {
                _ = blocked.TrySetResult();
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            await inner.WriteAsync(buffer, cancellationToken);
        }

        /// <inheritdoc/>
        public override void Flush() => inner.Flush();

        /// <inheritdoc/>
        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        /// <inheritdoc/>
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        /// <inheritdoc/>
        public override void SetLength(long value) => throw new NotSupportedException();

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }

    /// <summary>Receives connection states for deterministic lifecycle assertions.</summary>
    private sealed class StateSink : IObserver<DatabaseLinkConnectionState>
    {
        /// <summary>Ordered lifecycle notifications.</summary>
        private readonly Channel<DatabaseLinkConnectionState> _states = Channel.CreateUnbounded<DatabaseLinkConnectionState>();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnCompleted() => _states.Writer.TryComplete();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnError(Exception error) => _states.Writer.TryComplete(error);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public void OnNext(DatabaseLinkConnectionState value) => _states.Writer.TryWrite(value);

        /// <summary>Waits until the required connection state has been observed.</summary>
        /// <param name="expected">The required observed value or state.</param>
        /// <param name="token">The operation cancellation token.</param>
        /// <returns>The operation result or completion.</returns>
        public async Task Wait(DatabaseLinkConnectionState expected, CancellationToken token)
        {
            while (true)
            {
                var state = await _states.Reader.ReadAsync(token);
                if (state == expected)
                {
                    return;
                }
            }
        }
    }
}
