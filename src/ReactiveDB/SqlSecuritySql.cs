// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Authorization checks common to SQL binding and statement dispatch.</summary>
internal static class SqlSecuritySql
{
    /// <summary>Returns the first statement keyword.</summary>
    /// <param name="sql">Sql.</param>
    /// <returns>The operation result.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Head(string sql) => SqlTokens.Upper(sql, SqlTokens.Tokenize(sql)[0]);

    /// <summary>Checks whether a statement may change catalog security.</summary>
    /// <param name="sql">Sql.</param>
    /// <returns>The operation result.</returns>
    internal static bool MayAdminister(ReadOnlySpan<char> sql) =>
        sql.StartsWith("GRANT", StringComparison.OrdinalIgnoreCase)
        || sql.StartsWith("REVOKE", StringComparison.OrdinalIgnoreCase)
        || sql.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase)
        || sql.StartsWith("DROP", StringComparison.OrdinalIgnoreCase);

    /// <summary>Checks that a statement is an authorized query.</summary>
    /// <param name="sql">Sql.</param>
    /// <param name="permissions">Permissions.</param>
    internal static void CheckQuery(string sql, SqlPermissionContext permissions)
    {
        var head = Head(sql);
        if (head == "SHOW")
        {
            var match = SqlDescribe.Command.Match(sql.TrimEnd());
            if (match.Groups["list"].Success || match.Groups["all"].Success)
            {
                return;
            }
        }

        if (head is not ("SELECT" or "WITH" or "FROM" or "TABLE" or "VALUES"))
        {
            throw SqlSecurityCatalog.Denied();
        }

        CheckFunctions(sql, permissions);
    }

    /// <summary>Checks native function invocations before query binding.</summary>
    /// <param name="sql">Sql.</param>
    /// <param name="permissions">Permissions.</param>
    internal static void CheckFunctions(string sql, SqlPermissionContext permissions)
    {
        var tokens = SqlTokens.Tokenize(sql);
        for (var index = 0; index < tokens.Count - 1; index++)
        {
            if (tokens[index].Kind is not (SqlTokenKind.Word or SqlTokenKind.Quoted) || tokens[index + 1].Kind != SqlTokenKind.Open)
            {
                continue;
            }

            var name = SqlIdentifier.Decode(SqlTokens.Text(sql, tokens[index]));
            if (name.StartsWith("reactivedb_", StringComparison.OrdinalIgnoreCase) || SqlPermissionContext.IsNativeFunction(name))
            {
                permissions.Function(name);
            }
        }
    }
}
