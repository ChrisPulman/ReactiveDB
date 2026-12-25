// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Finds the SQL dialect of a source. Dialects have no state and are shared.</summary>
internal static class SqlDialects
{
    /// <summary>Gets the dialect of the ReactiveDB engine.</summary>
    internal static ISqlDialect Native { get; } = new NativeDialect();

    /// <summary>Gets the dialect of SQLite files.</summary>
    internal static ISqlDialect Sqlite { get; } = SqliteDialect.Create();

    /// <summary>Gets the dialect of PostgreSQL servers.</summary>
    internal static ISqlDialect PostgreSql { get; } = PostgreSqlDialect.Create();

    /// <summary>Gets the dialect of MySQL and MariaDB servers.</summary>
    internal static ISqlDialect MySql { get; } = MySqlDialect.Create();

    /// <summary>Gets the dialect of SQL Server.</summary>
    internal static ISqlDialect SqlServer { get; } = SqlServerDialect.Create();

    /// <summary>Gets the dialect of database links, which run only the operations that a server registers.</summary>
    internal static ISqlDialect Link { get; } = new ReadOnlyDialect(NativeNames.Relation, "A database link can only run the operations of its server.");

    /// <summary>Creates the dialect of data files. A relation is the table function that reads the file with its options.</summary>
    /// <param name="source">Gets the SQL that reads a relation, which is written after FROM.</param>
    /// <returns>The dialect.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ISqlDialect Files(Func<CatalogItem, string> source) =>
        new ReadOnlyDialect(source, "Data files can only be read. Import the file into a database to change its structure.");

    /// <summary>Finds the dialect of a connected source.</summary>
    /// <param name="provider">Connection rules of the source.</param>
    /// <returns>The dialect.</returns>
    internal static ISqlDialect For(ProviderDialect provider)
    {
        if (provider == ProviderDialect.Sqlite)
        {
            return Sqlite;
        }

        if (provider == ProviderDialect.PostgreSql)
        {
            return PostgreSql;
        }

        return provider == ProviderDialect.MySql ? MySql : SqlServer;
    }
}
