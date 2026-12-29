// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Security.Authentication;
using ReactiveDB.UI.Data.Links;
using ReactiveUI.Primitives;
using ReactiveUI.Primitives.Signals;

namespace ReactiveDB.UI.Data;

/// <summary>A remote ReactiveDB link that runs operations registered by its server.</summary>
internal sealed class LinkSession : IDataSession
{
    /// <summary>Name of the adapter.</summary>
    internal const string AdapterName = "Shared database";

    /// <summary>Text of a new editor when the server does not list its operations.</summary>
    private const string Manual = "-- This server does not list its operations. Replace this line with the name of one.";

    /// <summary>Where the server is.</summary>
    private readonly LinkTarget _target;

    /// <summary>Connection to the server.</summary>
    private readonly LinkConnection _connection;

    /// <summary>Owns the persistent reactive transport when the server advertises support.</summary>
    private readonly ReconnectingDatabaseLink? _reactive;

    /// <summary>Updates reachability from transport lifecycle changes.</summary>
    private readonly IDisposable? _connectionState;

    /// <summary>One until the operations read while opening have been shown.</summary>
    private int _isFresh = 1;

    /// <summary>Initializes a new instance of the <see cref="LinkSession"/> class.</summary>
    /// <param name="target">Where the server is.</param>
    /// <param name="connection">Owned connection that has asked for the operations.</param>
    private LinkSession(LinkTarget target, LinkConnection connection)
    {
        _target = target;
        _connection = connection;
        if (connection.Operations is not { } operations || !Array.Exists(operations, static operation => operation.SupportsSnapshots))
        {
            return;
        }

        _reactive = new(connection.ConnectReactiveAsync);
        _connectionState = _reactive.ConnectionState.Subscribe(state => IsReachable.Value = state == DatabaseLinkConnectionState.Connected);
    }

    /// <inheritdoc/>
    public string Name => _target.Name;

    /// <inheritdoc/>
    public string Adapter => AdapterName;

    /// <inheritdoc/>
    public Schema.ISqlDialect Dialect => Schema.SqlDialects.Link;

    /// <inheritdoc/>
    public string Location => _target.Location;

    /// <inheritdoc/>
    public bool CanImport => false;

    /// <inheritdoc/>
    public IObservable<long>? Changes => null;

    /// <inheritdoc/>
    public string StarterSql => ListsOperations ? "-- Replace this line with the name of an operation from the explorer." : Manual;

    /// <summary>Gets a value indicating whether the server supports pushed query snapshots.</summary>
    internal bool SupportsLiveQueries => _reactive is not null;

    /// <summary>Gets the lifecycle of the reactive connection, when supported.</summary>
    internal IObservable<DatabaseLinkConnectionState>? ConnectionState => _reactive?.ConnectionState;

    /// <summary>Gets a value indicating whether the server listed its operations.</summary>
    internal bool ListsOperations => _connection.Operations is not null;

    /// <summary>Gets the fingerprint of the certificate that the server knows this client by.</summary>
    internal string Fingerprint => _connection.Fingerprint;

    /// <summary>Gets a value indicating whether the last request reached the server. It changes on worker threads.</summary>
    internal StateSignal<bool> IsReachable { get; } = new(true);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IQueryChannel OpenChannel() => new LinkChannel(this);

    /// <summary>Lists the operations. The server is asked again after the first time, so that a refresh shows what it offers now.</summary>
    /// <param name="parent">Null for the operations. They have no entries of their own.</param>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Explorer entries.</returns>
    public async IAsyncEnumerable<CatalogItem> BrowseAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (parent is not null)
        {
            yield break;
        }

        if (Interlocked.Exchange(ref _isFresh, 0) == 0)
        {
            await ReconnectAsync(cancellationToken).ConfigureAwait(false);
        }

        foreach (var operation in _connection.Operations ?? [])
        {
            if (!operation.Name.StartsWith(LinkProtocol.ReservedPrefix, StringComparison.Ordinal))
            {
                yield return operation.Item;
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<ExecutionResult> ExecuteAsync(string sql, CancellationToken cancellationToken) => ScriptResult.RunAsync(OpenChannel(), sql, cancellationToken);

    /// <summary>Gets the name of an operation, which is all that a link accepts.</summary>
    /// <param name="relation">Operation in the explorer.</param>
    /// <returns>Its name.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public string SelectSql(CatalogItem relation) => relation.Name;

    /// <inheritdoc/>
    public ValueTask<long> ImportAsync(string table, RowShape rows, IProgress<long> progress, CancellationToken cancellationToken) =>
        throw new NotSupportedException("A database link runs only the operations that its server offers.");

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _connectionState?.Dispose();
        if (_reactive is not null)
        {
            await _reactive.DisposeAsync().ConfigureAwait(false);
        }

        _connection.Dispose();
        IsReachable.Dispose();
    }

    /// <summary>Opens a channel for queries that run without a question. On a database link, it refuses a name that has become a command.</summary>
    /// <param name="session">Any source.</param>
    /// <returns>The channel, owned by the caller.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IQueryChannel OpenQueries(IDataSession session) => session is LinkSession link ? new LinkChannel(link, true) : session.OpenChannel();

    /// <summary>Connects with certificate files.</summary>
    /// <param name="details">Connection settings.</param>
    /// <param name="cancellationToken">Stops the handshake.</param>
    /// <returns>The session.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Task<LinkSession> OpenAsync(LinkDetails details, CancellationToken cancellationToken) =>
        OpenAsync(new(details.Host, [details.Host], details.Port, CheckRevocation: details.CheckRevocation), LinkIdentity.Load(details), cancellationToken);

    /// <summary>Verifies both identities and lists the operations before the session is shown.</summary>
    /// <param name="target">Where the server is.</param>
    /// <param name="identity">Who the client is, owned by the session from now on.</param>
    /// <param name="cancellationToken">Stops the handshake.</param>
    /// <returns>The session.</returns>
    internal static async Task<LinkSession> OpenAsync(LinkTarget target, LinkIdentity identity, CancellationToken cancellationToken)
    {
        var connection = new LinkConnection(target, identity);
        try
        {
            _ = await connection.ListAsync(cancellationToken).ConfigureAwait(false);
            return new(target, connection);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Watches a named query across transport reconnects.</summary>
    /// <param name="operation">Registered query name.</param>
    /// <param name="cancellationToken">Stops the observation.</param>
    /// <returns>Committed remote snapshots.</returns>
    /// <exception cref="NotSupportedException">The server does not advertise reactive queries.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal IAsyncEnumerable<QueryObservation> WatchQueryAsync(string operation, CancellationToken cancellationToken) =>
        (_reactive ?? throw new NotSupportedException("This server does not support live queries.")).WatchQueryAsync(operation, cancellationToken);

    /// <summary>Reports whether the server pushes the rows of a query. It does not offer this for a query that reads an attached database.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Whether the query can be watched.</returns>
    internal bool CanWatch(string name) => _reactive is not null && Find(name) is { IsCommand: false, SupportsSnapshots: true };

    /// <summary>Finds an operation that the server listed.</summary>
    /// <param name="name">Name.</param>
    /// <returns>The operation, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal LinkOperation? Find(string name) => LinkOperation.Find(_connection.Operations, name);

    /// <summary>Asks the server again what it offers, which also finds out whether it can be reached.</summary>
    /// <param name="cancellationToken">Stops the request.</param>
    /// <returns>Completion after the server has answered.</returns>
    /// <exception cref="IOException">The server cannot be reached.</exception>
    /// <exception cref="AuthenticationException">The server refused the client certificate.</exception>
    internal async Task ReconnectAsync(CancellationToken cancellationToken)
    {
        try
        {
            _ = await _connection.ListAsync(cancellationToken).ConfigureAwait(false);
            IsReachable.Value = true;
        }
        catch (IOException)
        {
            IsReachable.Value = false;
            throw;
        }
    }

    /// <summary>Runs one operation.</summary>
    /// <param name="name">Registered name.</param>
    /// <param name="cancellationToken">Stops waiting. The server may still finish a command.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="UncertainCommandException">The command may have been executed.</exception>
    /// <exception cref="IOException">The server cannot be reached, or the connection was lost.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task<StatementResult> RunAsync(string name, CancellationToken cancellationToken) =>
        TrackAsync(token => _connection.RunAsync(Find(name) ?? new(name, true, null), token), cancellationToken);

    /// <summary>Runs a query without a question. The server is asked first whether the name still means a query.</summary>
    /// <param name="name">Registered name.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="State.InputException">The name means a command now, or the server does not offer it any more. Nothing was run.</exception>
    /// <exception cref="IOException">The server cannot be reached, or the connection was lost.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Task<StatementResult> QueryAsync(string name, CancellationToken cancellationToken) => TrackAsync(
        async token => await _connection.RunAsync(await _connection.FindQueryAsync(name, token).ConfigureAwait(false), token).ConfigureAwait(false),
        cancellationToken);

    /// <summary>Notes whether a request reached the server.</summary>
    /// <param name="request">Request.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The outcome.</returns>
    private async Task<StatementResult> TrackAsync(Func<CancellationToken, Task<StatementResult>> request, CancellationToken cancellationToken)
    {
        try
        {
            var result = await request(cancellationToken).ConfigureAwait(false);
            IsReachable.Value = true;
            return result;
        }
        catch (Exception error) when (error is IOException or UncertainCommandException { IsUnreachable: true })
        {
            IsReachable.Value = false;
            throw;
        }
        catch (State.InputException)
        {
            // The server has answered, although it does not offer the query any more.
            IsReachable.Value = true;
            throw;
        }
    }
}
