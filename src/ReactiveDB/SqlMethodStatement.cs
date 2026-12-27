// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Reads CREATE INDEX with an access method or a collation, and REINDEX.</summary>
/// <param name="Index">Stored index name.</param>
/// <param name="Table">Stored table name, empty for REINDEX.</param>
/// <param name="Preserve">Whether an existing index is kept.</param>
/// <param name="Definition">New declaration, or null for REINDEX.</param>
internal sealed record SqlMethodStatement(string Index, string Table, bool Preserve, SqlMethodDefinition? Definition)
{
    /// <summary>Single-column declaration and rebuild grammar.</summary>
    private static readonly Regex Grammar = new(
        @"\A\s*(?:CREATE\s+(?<unique>UNIQUE\s+)?INDEX\s+(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<index>\w+)\s+ON\s+(?<table>\w+)"
        + @"(?:\s+USING\s+(?<method>\w+)\s*\(\s*(?<column>\w+)\s*\)(?:\s+WITH\s*\((?<options>[^()]*)\))?"
        + @"|\s*\(\s*(?<column>\w+)\s+COLLATE\s+(?<collation>\w+(?:\.\w+)*)\s*\))"
        + @"|REINDEX\s+(?<index>\w+))\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Parses a statement that this grammar owns.</summary>
    /// <param name="sql">Normalized statement with bound names.</param>
    /// <returns>The statement, or null for another statement.</returns>
    /// <exception cref="FormatException">The method, an option or a clause is not supported.</exception>
    internal static SqlMethodStatement? Parse(string sql)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("CREATE", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("REINDEX", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var groups = Grammar.Match(sql).Groups;
        var index = groups["index"].Value;
        if (index.Length == 0)
        {
            return null;
        }

        var table = groups["table"].Value;
        if (table.Length == 0)
        {
            return new(index, table, false, null);
        }

        if (groups["unique"].Success)
        {
            throw new FormatException("UNIQUE cannot be combined with an index method or a collation.");
        }

        return new(index, table, groups["preserve"].Success, Define(index, groups));
    }

    /// <summary>Binds the method, its options and its current version.</summary>
    /// <param name="index">Stored index name.</param>
    /// <param name="groups">Parsed declaration.</param>
    /// <returns>Current declaration.</returns>
    /// <exception cref="FormatException">The method or an option is not supported.</exception>
    private static SqlMethodDefinition Define(string index, GroupCollection groups)
    {
        var column = groups["column"].Value;
        var collation = groups["collation"];
        if (collation.Success)
        {
            return new SqlMethodDefinition(index, SqlMethodDefinition.Collated, column, string.Empty, SqlCollation.Parse(collation.Value)).Renew();
        }

        var options = groups["options"];
        var requested = groups["method"].Value;
        var method = requested.ToUpperInvariant();
        return method switch
        {
            SqlMethodDefinition.Spatial when options.Success => throw new FormatException("RTREE indexes have no options."),
            SqlMethodDefinition.Spatial => new SqlMethodDefinition(index, method, column, string.Empty).Renew(),
            SqlMethodDefinition.Neighbor => new SqlMethodDefinition(index, method, column, string.Empty, null, Vector(options)).Renew(),
            _ => throw new FormatException($"Unsupported index method '{requested}'. Use RTREE or HNSW."),
        };

        static SqlVectorOptions Vector(Group options) => options.Success ? SqlVectorOptions.Parse(options.Value) : SqlVectorOptions.Default;
    }
}
