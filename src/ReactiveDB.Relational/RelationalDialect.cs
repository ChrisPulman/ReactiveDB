// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>SQL quoting and paging conventions selected by the live adapters.</summary>
internal enum RelationalDialect
{
    /// <summary>SQLite syntax.</summary>
    Sqlite = 0,

    /// <summary>PostgreSQL syntax.</summary>
    PostgreSql = 1,

    /// <summary>MySQL syntax.</summary>
    MySql = 2,

    /// <summary>SQL Server.</summary>
    SqlServer = 3,
}
