// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.Tests.Data.Admin;

/// <summary>An empty database of its own for one test. Lists about a PostgreSQL server cover the complete database, so a schema would show the tables of other tests.</summary>
internal sealed class AdminDatabase : IAsyncDisposable
{
    /// <summary>Scope that reaches the server and, except on PostgreSQL, is the database.</summary>
    private readonly ServerScope _scope;

    /// <summary>Initializes a new instance of the <see cref="AdminDatabase"/> class.</summary>
    /// <param name="scope">Scope that reaches the server.</param>
    /// <param name="details">Settings that reach the database.</param>
    /// <param name="session">Open session.</param>
    private AdminDatabase(ServerScope scope, ServerDetails details, ProviderSession session)
    {
        _scope = scope;
        Details = details;
        Session = session;
        Schema = scope.Dialect == ProviderDialect.Sqlite ? null : scope.Schema;
        if (scope.Dialect == ProviderDialect.PostgreSql)
        {
            Schema = "public";
        }
    }

    /// <summary>Gets settings that reach the database.</summary>
    internal ServerDetails Details { get; }

    /// <summary>Gets the open session.</summary>
    internal ProviderSession Session { get; }

    /// <summary>Gets the schema of new tables, or null for a file.</summary>
    internal string? Schema { get; }

    /// <summary>Gets a value indicating whether the database is one of several on a PostgreSQL server.</summary>
    private bool IsOwned => !ReferenceEquals(Session, _scope.Session);

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (IsOwned)
        {
            await Session.DisposeAsync();
            _ = await _scope.Session.ExecuteAsync($"DROP DATABASE {Details.Database} WITH (FORCE)", CancellationToken.None);
        }

        await _scope.DisposeAsync();
    }

    /// <summary>Creates a database when its server is available.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <returns>The database, or null.</returns>
    internal static async Task<AdminDatabase?> TryOpenAsync(string adapter)
    {
        var scope = await Servers.TryOpenAsync(adapter);
        if (scope is null)
        {
            return null;
        }

        if (scope.Dialect != ProviderDialect.PostgreSql)
        {
            return new(scope, scope.Details, scope.Session);
        }

        var details = scope.Details with { Database = $"{scope.Schema}_db", Extra = string.Empty };
        _ = await scope.Session.ExecuteAsync($"CREATE DATABASE {details.Database}", CancellationToken.None);
        return new(scope, details, await scope.AnotherAsync(details));
    }

    /// <summary>Creates a database.</summary>
    /// <param name="adapter">Available adapter.</param>
    /// <returns>The database.</returns>
    /// <exception cref="InvalidOperationException">The server is not available.</exception>
    internal static async Task<AdminDatabase> OpenAsync(string adapter) => await TryOpenAsync(adapter) ?? throw new InvalidOperationException($"No {adapter} server is available.");

    /// <summary>Writes the statements that remove an account with its rights. SQL Server first ends the connections that wait in the pool.</summary>
    /// <param name="adapter">Adapter.</param>
    /// <param name="user">Account as SQL writes it.</param>
    /// <returns>The script.</returns>
    internal static string RemovalSql(string adapter, string user) => adapter switch
    {
        Servers.MySql => $"DROP USER {user}",
        Servers.SqlServer => $"""
            DECLARE @name sysname = N'{user.Replace("'", "''", StringComparison.Ordinal)}', @end nvarchar(max), @left int = 200;
            ALTER LOGIN {user} DISABLE; DROP USER {user};
            WHILE @left > 0
            BEGIN
              SELECT @end = STRING_AGG(CONCAT(N'KILL ', session_id), N';') FROM sys.dm_exec_sessions WHERE @name IN (login_name, QUOTENAME(login_name));
              -- A connection can end by itself before this ends it.
              BEGIN TRY EXEC(@end) END TRY BEGIN CATCH SET @end = NULL END CATCH;
              BEGIN TRY DROP LOGIN {user}; SET @left = 0 END TRY
              BEGIN CATCH SET @left -= 1; IF @left = 0 THROW; WAITFOR DELAY '00:00:00.050' END CATCH
            END
            """,
        _ => $"DROP OWNED BY {user}; DROP ROLE {user}",
    };

    /// <summary>Opens another session on the database.</summary>
    /// <param name="user">Account, or null for the same one.</param>
    /// <param name="password">Password of the account.</param>
    /// <returns>The session, owned by the caller.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task<ProviderSession> AnotherAsync(string? user = null, string password = "") =>
        _scope.AnotherAsync(user is null ? Details : Details with { User = user, Password = password });
}
