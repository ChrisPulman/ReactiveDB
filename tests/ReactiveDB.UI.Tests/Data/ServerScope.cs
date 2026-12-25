// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data;

/// <summary>An empty relational database or schema that belongs to one test.</summary>
internal sealed class ServerScope : IAsyncDisposable
{
    /// <summary>Directory of a file database, or null for a server.</summary>
    private readonly TemporaryDirectory? _directory;

    /// <summary>Session that created the schema or database and removes it, or null for a file.</summary>
    private readonly IDataSession? _owner;

    /// <summary>Initializes a new instance of the <see cref="ServerScope"/> class.</summary>
    /// <param name="dialect">Adapter.</param>
    /// <param name="details">Settings that reach the scope.</param>
    /// <param name="schema">Schema shown by the explorer.</param>
    /// <param name="session">Open session.</param>
    /// <param name="directory">Directory of a file database, or null.</param>
    /// <param name="owner">Session that removes the schema or database, or null.</param>
    private ServerScope(ProviderDialect dialect, ServerDetails details, string schema, ProviderSession session, TemporaryDirectory? directory, IDataSession? owner)
    {
        Dialect = dialect;
        Details = details;
        Schema = schema;
        Session = session;
        _directory = directory;
        _owner = owner;
    }

    /// <summary>Gets the adapter.</summary>
    internal ProviderDialect Dialect { get; }

    /// <summary>Gets settings that reach the scope. The host of a file database is its path.</summary>
    internal ServerDetails Details { get; }

    /// <summary>Gets the schema in which unqualified names are found.</summary>
    internal string Schema { get; }

    /// <summary>Gets the open session.</summary>
    internal ProviderSession Session { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await Session.DisposeAsync();
        if (_owner is not null)
        {
            _ = await _owner.ExecuteAsync(RemovalSql(), CancellationToken.None);
            await _owner.DisposeAsync();
        }

        _directory?.Dispose();
    }

    /// <summary>Creates an empty SQLite file.</summary>
    /// <returns>The scope.</returns>
    internal static async Task<ServerScope> CreateFileAsync()
    {
        var directory = new TemporaryDirectory();
        var path = directory.File("scope.db");
        var session = (ProviderSession)await SourceFactory.OpenSqliteAsync(path, true, CancellationToken.None);
        return new(ProviderDialect.Sqlite, new(path, 0, string.Empty, string.Empty, string.Empty, string.Empty), "main", session, directory, null);
    }

    /// <summary>Creates an empty schema on a server.</summary>
    /// <param name="dialect">Server adapter.</param>
    /// <param name="server">Settings that can create schemas.</param>
    /// <returns>The scope.</returns>
    internal static async Task<ServerScope> CreateSchemaAsync(ProviderDialect dialect, ServerDetails server)
    {
        var schema = $"ui_test_{Guid.NewGuid():N}";
        var owner = await SourceFactory.OpenServerAsync(dialect, server, CancellationToken.None);
        _ = await owner.ExecuteAsync($"CREATE SCHEMA {schema}", CancellationToken.None);
        var details = dialect == ProviderDialect.PostgreSql ? server with { Extra = $"Search Path={schema}" } : server with { Database = schema };
        return new(dialect, details, schema, (ProviderSession)await SourceFactory.OpenServerAsync(dialect, details, CancellationToken.None), null, owner);
    }

    /// <summary>Creates an empty database on a SQL Server, whose schemas do not separate enough: names in catalogs, options and backups belong to a database.</summary>
    /// <param name="server">Settings that can create databases.</param>
    /// <returns>The scope.</returns>
    internal static async Task<ServerScope> CreateDatabaseAsync(ServerDetails server)
    {
        var name = $"ui_test_{Guid.NewGuid():N}";
        var owner = await SourceFactory.OpenServerAsync(ProviderDialect.SqlServer, server, CancellationToken.None);
        _ = await owner.ExecuteAsync($"CREATE DATABASE {name}", CancellationToken.None);
        var details = server with { Database = name };
        return new(ProviderDialect.SqlServer, details, "dbo", (ProviderSession)await SourceFactory.OpenServerAsync(ProviderDialect.SqlServer, details, CancellationToken.None), null, owner);
    }

    /// <summary>Opens another session on the same database.</summary>
    /// <param name="details">Changed settings, or null for the same ones.</param>
    /// <returns>The session, owned by the caller.</returns>
    internal async Task<ProviderSession> AnotherAsync(ServerDetails? details = null)
    {
        var server = details ?? Details;
        return (ProviderSession)(_directory is null
            ? await SourceFactory.OpenServerAsync(Dialect, server, CancellationToken.None)
            : await SourceFactory.OpenSqliteAsync(server.Host, false, server.IsReadOnly, CancellationToken.None));
    }

    /// <summary>Writes the statement that removes the schema or database, also when a test left connections open.</summary>
    /// <returns>The statement.</returns>
    private string RemovalSql()
    {
        if (Dialect == ProviderDialect.SqlServer)
        {
            return ServerSql.RemoveDatabase(Details.Database);
        }

        return Dialect == ProviderDialect.PostgreSql ? $"DROP SCHEMA {Schema} CASCADE" : $"DROP SCHEMA {Schema}";
    }
}
