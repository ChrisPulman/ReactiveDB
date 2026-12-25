// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Diagnostics.CodeAnalysis;

namespace ReactiveDB.UI.Data;

/// <summary>The only place where text that was put together at run time becomes a command for a relational database.</summary>
internal static class SqlCommandText
{
    /// <summary>
    /// Sets the text of a command. The text is either a script that the user wrote or approved, or a generated statement in which the
    /// dialect quotes names and literals and other values are bound as parameters. Never pass text that contains unquoted names or values.
    /// </summary>
    /// <param name="command">Command of the adapter.</param>
    /// <param name="sql">Complete command text.</param>
    [SuppressMessage(
        "Security",
        "CA2100:Review SQL queries for security vulnerabilities",
        Justification = "Accepted by the maintainer for this method only: running SQL written by the user is the purpose of the application, and generated text never holds unquoted input.")]
    internal static void Set(DbCommand command, string sql) => command.CommandText = sql;
}
