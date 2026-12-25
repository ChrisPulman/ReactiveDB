// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Type names of one SQL dialect for the values of another one.</summary>
/// <param name="Names">Names of the common types.</param>
/// <param name="Tiny">Whole numbers of 8 bits with a sign.</param>
/// <param name="Small">Whole numbers of 16 bits.</param>
/// <param name="Huge">Whole numbers of more than 64 bits.</param>
/// <param name="Real">Approximate numbers of 32 bits.</param>
/// <param name="Exact">Exact numbers, before the precision and scale.</param>
/// <param name="Digits">Most digits of an exact number.</param>
/// <param name="Limited">Text with a length, before the length.</param>
/// <param name="Length">Longest text with a length.</param>
/// <param name="Json">JSON documents.</param>
internal sealed record TypeTable(
    SqlTypeNames Names,
    string Tiny,
    string Small,
    string Huge,
    string Real,
    string Exact,
    int Digits,
    string Limited,
    int Length,
    string Json)
{
    /// <summary>Names in the ReactiveDB engine.</summary>
    private static readonly TypeTable Native = new(
        new("BOOLEAN", "INTEGER", "BIGINT", "DOUBLE", "DECIMAL(38,10)", "VARCHAR", "BLOB", "UUID", "DATE", "TIME", "TIMESTAMP", "TIMESTAMPTZ"),
        "TINYINT",
        "SMALLINT",
        "HUGEINT",
        "FLOAT",
        "DECIMAL",
        38,
        "VARCHAR",
        int.MaxValue - 1,
        "JSON");

    /// <summary>Names in SQLite.</summary>
    private static readonly TypeTable Sqlite = new(
        ProviderDialect.Sqlite.Types,
        "INTEGER",
        "INTEGER",
        "TEXT",
        "REAL",
        "NUMERIC",
        1000,
        "VARCHAR",
        int.MaxValue - 1,
        "TEXT");

    /// <summary>Names in PostgreSQL.</summary>
    private static readonly TypeTable PostgreSql = new(
        ProviderDialect.PostgreSql.Types,
        "smallint",
        "smallint",
        "numeric(39,0)",
        "real",
        "numeric",
        1000,
        "varchar",
        10_485_760,
        "jsonb");

    /// <summary>Names in MySQL and MariaDB.</summary>
    private static readonly TypeTable MySql = new(
        ProviderDialect.MySql.Types,
        "TINYINT",
        "SMALLINT",
        "DECIMAL(39,0)",
        "FLOAT",
        "DECIMAL",
        65,
        "VARCHAR",
        16_383,
        "JSON")
    { KeyLength = 255 };

    /// <summary>Names in SQL Server.</summary>
    private static readonly TypeTable SqlServer = new(
        ProviderDialect.SqlServer.Types,
        "smallint",
        "smallint",
        "decimal(38,0)",
        "real",
        "decimal",
        38,
        "nvarchar",
        4000,
        "nvarchar(max)")
    { KeyLength = 450 };

    /// <summary>Gets the length of text in keys and indexes, or null when any text can be indexed.</summary>
    internal int? KeyLength { get; private init; }

    /// <summary>Finds the names of a dialect.</summary>
    /// <param name="dialect">Dialect.</param>
    /// <returns>Its names. Data files have those of the ReactiveDB engine.</returns>
    internal static TypeTable For(ISqlDialect dialect)
    {
        if (dialect == SqlDialects.PostgreSql)
        {
            return PostgreSql;
        }

        if (dialect == SqlDialects.MySql)
        {
            return MySql;
        }

        if (dialect == SqlDialects.SqlServer)
        {
            return SqlServer;
        }

        return dialect == SqlDialects.Sqlite ? Sqlite : Native;
    }
}
