// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Data.SqlClient;
using MySqlConnector;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>An empty relational source of its own for one test. SQLite is always available, and servers are used when an environment variable names them.</summary>
internal sealed class RelationalSource : IAsyncDisposable
{
    /// <summary>Directory of the SQLite file.</summary>
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Removes the schema or database of a server.</summary>
    private readonly Func<Task>? _remove;

    /// <summary>Initializes a new instance of the <see cref="RelationalSource"/> class.</summary>
    /// <param name="provider">Adapter.</param>
    /// <param name="text">Connection string, or null for SQLite.</param>
    /// <param name="schema">Schema of the test, or null for SQLite.</param>
    /// <param name="remove">Removes the schema or database, or null for SQLite.</param>
    private RelationalSource(ProviderDialect provider, string? text, string? schema, Func<Task>? remove)
    {
        Provider = provider;
        Schema = schema;
        Dialect = SqlDialects.For(provider);
        Database = provider.Connect(text ?? $"Data Source={_directory.File("test.sqlite")};Pooling=False;Default Timeout=30");
        _remove = remove;
    }

    /// <summary>Gets the adapter.</summary>
    internal ProviderDialect Provider { get; }

    /// <summary>Gets the database.</summary>
    internal RelationalDatabase Database { get; }

    /// <summary>Gets the SQL writer.</summary>
    internal ISqlDialect Dialect { get; }

    /// <summary>Gets the schema of the test, or null.</summary>
    internal string? Schema { get; }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_remove is not null)
        {
            await _remove();
        }

        _directory.Dispose();
    }

    /// <summary>Lists the adapters available on this computer.</summary>
    /// <returns>Adapter names.</returns>
    internal static IEnumerable<string> Names()
    {
        yield return ProviderDialect.Sqlite.Name;
        foreach (var provider in ProviderDialect.Servers)
        {
            if (Text(provider) is not null)
            {
                yield return provider.Name;
            }
        }
    }

    /// <summary>Opens an adapter with an empty schema.</summary>
    /// <param name="name">Adapter name.</param>
    /// <returns>The source.</returns>
    internal static async Task<RelationalSource> OpenAsync(string name)
    {
        if (name == ProviderDialect.Sqlite.Name)
        {
            return new(ProviderDialect.Sqlite, null, null, null);
        }

        var provider = Array.Find([.. ProviderDialect.Servers], server => server.Name == name)!;
        var text = Text(provider)!;
        var administrator = provider.Connect(text);
        var schema = $"edit_{Guid.NewGuid():N}";
        if (provider != ProviderDialect.SqlServer)
        {
            await RunAsync($"CREATE SCHEMA {schema}");
            return new(provider, text, schema, () => RunAsync($"DROP SCHEMA {schema}{(provider == ProviderDialect.PostgreSql ? " CASCADE" : string.Empty)}"));
        }

        // A schema of SQL Server is not removed together with its tables, so each test gets a database.
        await RunAsync($"CREATE DATABASE {schema}");
        return new(
            provider,
            new SqlConnectionStringBuilder(text) { InitialCatalog = schema }.ConnectionString,
            "dbo",
            () => RunAsync(ServerSql.RemoveDatabase(schema)));

        Task RunAsync(string sql) => administrator.ExecuteSqlAsync(sql, null, CancellationToken.None);
    }

    /// <summary>Runs a statement, replacing "@@" with the schema of the test.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>Affected rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<int> ExecuteAsync(string sql) => Database.ExecuteSqlAsync(Qualify(sql), null, CancellationToken.None);

    /// <summary>Runs a query and joins its values.</summary>
    /// <param name="sql">Query, where "@@" stands for the schema of the test.</param>
    /// <returns>Rows separated by semicolons and values by vertical bars.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<string> TextAsync(string sql) =>
        SessionReader.TextAsync(ResultSet.FromRecords(project => Database.QuerySqlAsync(Qualify(sql), null, project, CancellationToken.None)).Rows);

    /// <summary>Reads the connection string of a server.</summary>
    /// <param name="provider">Adapter.</param>
    /// <returns>The connection string, or null when the server is not available.</returns>
    private static string? Text(ProviderDialect provider)
    {
        var text = Environment.GetEnvironmentVariable(provider.Name switch
        {
            Servers.PostgreSql => "REACTIVEDB_UI_POSTGRES",
            Servers.MySql => "REACTIVEDB_UI_MYSQL",
            _ => "REACTIVEDB_UI_SQLSERVER",
        });
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return provider == ProviderDialect.MySql ? new MySqlConnectionStringBuilder(text) { AllowUserVariables = true }.ConnectionString : text;
    }

    /// <summary>Inserts the schema of the test into a statement.</summary>
    /// <param name="sql">Statement.</param>
    /// <returns>The complete statement.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Qualify(string sql) => ServerSql.For(Provider.Name, sql).Replace("@@", Schema is null ? string.Empty : $"{Schema}.", StringComparison.Ordinal);
}
