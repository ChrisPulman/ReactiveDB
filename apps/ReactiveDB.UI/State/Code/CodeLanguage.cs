// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Code;

/// <summary>Languages with their own words and quoting.</summary>
internal enum CodeLanguage
{
    /// <summary>Text that is not SQL.</summary>
    Plain = 0,

    /// <summary>SQL of ReactiveDB, also used for data files.</summary>
    Native = 1,

    /// <summary>SQL of SQLite.</summary>
    Sqlite = 2,

    /// <summary>SQL of PostgreSQL.</summary>
    PostgreSql = 3,

    /// <summary>SQL of MySQL and MariaDB.</summary>
    MySql = 4,

    /// <summary>SQL of SQL Server.</summary>
    SqlServer = 5,
}
