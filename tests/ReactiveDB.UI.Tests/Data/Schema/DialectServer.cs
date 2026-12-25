// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Opens the database of an engine. Tests of a server end at once when the environment does not name one.</summary>
internal static class DialectServer
{
    /// <summary>Environment variable with the connection text of a PostgreSQL server.</summary>
    private const string PostgreSql = "REACTIVEDB_UI_POSTGRES";

    /// <summary>Environment variable with the connection text of a MySQL or MariaDB server.</summary>
    private const string MySql = "REACTIVEDB_UI_MYSQL";

    /// <summary>Environment variable with the connection text of a SQL Server.</summary>
    private const string SqlServer = "REACTIVEDB_UI_SQLSERVER";

    /// <summary>Opens an empty database for one test.</summary>
    /// <param name="engine">Engine.</param>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    internal static Task OpenAsync(DialectEngine engine, Func<DialectSource, Task> use) => engine switch
    {
        DialectEngine.Native => DialectNativeSource.OpenAsync(use),
        DialectEngine.Sqlite => DialectSqliteSource.OpenAsync(use),
        DialectEngine.PostgreSql => UseAsync(PostgreSql, DialectPostgreSqlSource.OpenAsync, use),
        DialectEngine.MySql => UseAsync(MySql, DialectMySqlSource.OpenAsync, use),
        _ => UseAsync(SqlServer, DialectSqlServerSource.OpenAsync, use),
    };

    /// <summary>Reports whether the tests of an engine run. Servers need an environment variable.</summary>
    /// <param name="engine">Engine.</param>
    /// <returns>Whether the engine can be used.</returns>
    internal static bool IsAvailable(DialectEngine engine) => engine switch
    {
        DialectEngine.PostgreSql => Address(PostgreSql) is not null,
        DialectEngine.MySql => Address(MySql) is not null,
        DialectEngine.SqlServer => Address(SqlServer) is not null,
        _ => true,
    };

    /// <summary>Creates a schema name that no other test uses.</summary>
    /// <returns>The name.</returns>
    internal static string CreateName() => $"ui_dialect_{Guid.NewGuid():N}";

    /// <summary>Opens a server that the environment names.</summary>
    /// <param name="variable">Environment variable.</param>
    /// <param name="open">Opens the server.</param>
    /// <param name="use">Uses the database.</param>
    /// <returns>Completion.</returns>
    private static Task UseAsync(string variable, Func<string, Func<DialectSource, Task>, Task> open, Func<DialectSource, Task> use) =>
        Address(variable) is { } server ? open(server, use) : Task.CompletedTask;

    /// <summary>Reads the connection text of a server.</summary>
    /// <param name="variable">Environment variable.</param>
    /// <returns>The text, or null when there is no server.</returns>
    private static string? Address(string variable) => Environment.GetEnvironmentVariable(variable) is { Length: > 0 } server ? server : null;
}
