// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Threading.Channels;

namespace ReactiveDB;

/// <summary>Provides connection-local catalog bindings and snapshot joins over independent databases.</summary>
[System.Diagnostics.DebuggerDisplay("Attachments = {_bindings.Count}")]
public sealed class DatabaseConnection : ISqlReturningExecutor, IAsyncDisposable
{
    /// <summary>Serializes mutations with publication and release of file handles.</summary>
    private readonly Channel<byte> _gate = Channel.CreateBounded<byte>(1);

    /// <summary>Default catalog.</summary>
    private readonly SqlAttachedDatabase _primary;

    /// <summary>Optional host file capability.</summary>
    private readonly SqlFileAccess? _grant;

    /// <summary>Copy-on-write bindings, cleared on disposal.</summary>
    private volatile Dictionary<string, SqlAttachedDatabase>? _bindings = SqlSession.CreateRegistry<SqlAttachedDatabase>();

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    public DatabaseConnection(Database primary)
        : this(primary, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    /// <param name="attachmentRoot">Trusted directory for local file attachments, or null to disable them.</param>
    public DatabaseConnection(Database primary, string? attachmentRoot)
    {
        ArgumentNullException.ThrowIfNull(primary);
        _primary = new(primary, false);
        _grant = SqlFileAccess.Grant(attachmentRoot);
        _ = _gate.Writer.TryWrite(0);
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    public DatabaseConnection(DatabaseFile primary)
        : this(primary, null)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="DatabaseConnection"/> class.</summary>
    /// <param name="primary">Caller-owned primary database.</param>
    /// <param name="attachmentRoot">Trusted directory for local file attachments, or null to disable them.</param>
    public DatabaseConnection(DatabaseFile primary, string? attachmentRoot)
    {
        ArgumentNullException.ThrowIfNull(primary);
        _primary = new(primary, false, false);
        _grant = SqlFileAccess.Grant(attachmentRoot);
        _ = _gate.Writer.TryWrite(0);
    }

    /// <summary>Gets a copy of the attached catalog names, excluding the primary database.</summary>
    public IReadOnlyList<string> AttachedDatabases => [.. Bindings.Keys];

    /// <summary>Gets the current immutable binding set.</summary>
    private Dictionary<string, SqlAttachedDatabase> Bindings => _bindings ?? throw new ObjectDisposedException(nameof(DatabaseConnection));

    /// <summary>Attaches a borrowed database without transferring ownership.</summary>
    /// <param name="alias">Unique connection-local catalog name.</param>
    /// <param name="database">Caller-owned database.</param>
    /// <param name="readOnly">Disallow writes through this binding.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The attachment operation.</returns>
    public ValueTask AttachAsync(string alias, Database database, bool readOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return AddAsync(alias, new(database, readOnly), null, readOnly, cancellationToken);
    }

    /// <summary>Attaches a borrowed database without transferring ownership.</summary>
    /// <param name="alias">Unique connection-local catalog name.</param>
    /// <param name="database">Caller-owned database.</param>
    /// <param name="readOnly">Disallow writes through this binding.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The attachment operation.</returns>
    public ValueTask AttachAsync(string alias, DatabaseFile database, bool readOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(database);
        return AddAsync(alias, new(database, readOnly, false), null, readOnly, cancellationToken);
    }

    /// <summary>Attaches a local database for the lifetime of this binding.</summary>
    /// <param name="alias">Unique connection-local catalog name.</param>
    /// <param name="path">A .dbrx path under the granted directory or :memory:.</param>
    /// <param name="readOnly">Disallow writes through this binding.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>The attachment operation.</returns>
    public ValueTask AttachAsync(string alias, string path, bool readOnly, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(path);
        return AddAsync(alias, null, path, readOnly, cancellationToken);
    }

    /// <summary>Removes a binding and releases any owned file.</summary>
    /// <param name="alias">Attached catalog name.</param>
    /// <param name="cancellationToken">Cancellation before removal.</param>
    /// <returns>The detach operation.</returns>
    public async ValueTask DetachAsync(string alias, CancellationToken cancellationToken)
    {
        SqlAttachmentCommand.ValidateAlias(alias);
        _ = await _gate.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var bindings = Bindings;
            var database = bindings[alias];
            var copy = new Dictionary<string, SqlAttachedDatabase>(bindings, bindings.Comparer);
            _ = copy.Remove(alias);
            _bindings = copy;
            await database.CloseAsync().ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Captures committed relation snapshots before returning a row stream.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Rows from the captured catalogs.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> QuerySql(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        var bindings = Bindings;
        var snapshot = _primary.Current;
        return bindings.Count == 0 ? snapshot.QuerySql(sql, cancellationToken) : snapshot.QueryAttached(sql, new(bindings, snapshot), cancellationToken);
    }

    /// <inheritdoc/>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        cancellationToken.ThrowIfCancellationRequested();
        if (SqlAttachmentCommand.Parse(sql) is { } command)
        {
            if (command.Path is { } path)
            {
                await AttachAsync(command.Alias, path, command.ReadOnly, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                await DetachAsync(command.Alias, cancellationToken).ConfigureAwait(false);
            }

            return 0;
        }

        _ = await _gate.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (executor, statement) = SqlAttachmentWrite.Bind(sql, _primary, Bindings);
            return await executor.ExecuteSqlAsync(statement, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <inheritdoc/>
    public async ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(sql);
        _ = await _gate.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var (executor, statement) = SqlAttachmentWrite.Bind(sql, _primary, Bindings);
            return await executor.ExecuteReturningAsync(statement, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _ = await _gate.Reader.ReadAsync().ConfigureAwait(false);
        try
        {
            if (_bindings is { } bindings)
            {
                _bindings = null;
                foreach (var database in bindings.Values)
                {
                    await database.CloseAsync().ConfigureAwait(false);
                }
            }
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }

    /// <summary>Reserves an alias before opening an owned handle.</summary>
    /// <param name="alias">Catalog name.</param>
    /// <param name="borrowed">Optional host handle.</param>
    /// <param name="path">Path for an owned attachment.</param>
    /// <param name="readOnly">Mutation restriction.</param>
    /// <param name="token">Opening cancellation.</param>
    /// <returns>The publication operation.</returns>
    /// <exception cref="InvalidOperationException">The alias is already bound.</exception>
    private async ValueTask AddAsync(string alias, SqlAttachedDatabase? borrowed, string? path, bool readOnly, CancellationToken token)
    {
        SqlAttachmentCommand.ValidateAlias(alias);
        _ = await _gate.Reader.ReadAsync(token).ConfigureAwait(false);
        try
        {
            var bindings = Bindings;
            if (bindings.ContainsKey(alias))
            {
                throw new InvalidOperationException("The catalog alias is already attached.");
            }

            var database = borrowed ?? (path == ":memory:"
                ? new SqlAttachedDatabase(new Database(), readOnly)
                : new SqlAttachedDatabase(await SqlAttachmentFile.OpenAsync(_grant, path!, readOnly, token).ConfigureAwait(false), readOnly, true));
            _bindings = new(bindings, bindings.Comparer) { [alias] = database };
        }
        finally
        {
            _ = _gate.Writer.TryWrite(0);
        }
    }
}
