// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Languages for which questions and guided tasks write SQL.</summary>
[Flags]
internal enum SqlFlavor
{
    /// <summary>No source.</summary>
    None = 0,

    /// <summary>The ReactiveDB engine, which also reads data files.</summary>
    Native = 1 << 0,

    /// <summary>SQLite files.</summary>
    Sqlite = 1 << 1,

    /// <summary>PostgreSQL servers.</summary>
    PostgreSql = 1 << 2,

    /// <summary>MySQL and MariaDB servers.</summary>
    MySql = 1 << 3,

    /// <summary>SQL Server.</summary>
    SqlServer = 1 << 4,

    /// <summary>Every relational source other than ReactiveDB.</summary>
    Servers = Sqlite | PostgreSql | MySql | SqlServer,

    /// <summary>Every source.</summary>
    All = Native | Servers,
}
