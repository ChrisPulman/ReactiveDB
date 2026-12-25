// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Databases on which generated statements are run.</summary>
public enum DialectEngine
{
    /// <summary>The ReactiveDB engine in memory.</summary>
    Native = 0,

    /// <summary>A SQLite file.</summary>
    Sqlite = 1,

    /// <summary>A PostgreSQL server, when the environment names one.</summary>
    PostgreSql = 2,

    /// <summary>A MySQL or MariaDB server, when the environment names one.</summary>
    MySql = 3,

    /// <summary>A SQL Server, when the environment names one.</summary>
    SqlServer = 4,
}
