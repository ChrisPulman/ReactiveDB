// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Orders the views and functions of a script, so that each one follows those that it uses.</summary>
internal sealed class ScriptOrder
{
    /// <summary>All entries.</summary>
    private readonly List<ScriptEntry> _entries;

    /// <summary>Entries with the same name.</summary>
    private readonly Dictionary<string, List<ScriptEntry>> _named = NativeWords.Map<List<ScriptEntry>>();

    /// <summary>Entries that have a place.</summary>
    private readonly HashSet<ScriptEntry> _visited = [];

    /// <summary>Initializes a new instance of the <see cref="ScriptOrder"/> class.</summary>
    /// <param name="entries">Views and functions.</param>
    internal ScriptOrder(List<ScriptEntry> entries)
    {
        _entries = entries;
        foreach (var entry in entries)
        {
            ref var named = ref CollectionsMarshal.GetValueRefOrAddDefault(_named, entry.Item.Name, out _);
            (named ??= []).Add(entry);
        }
    }

    /// <summary>Takes the functions that tables call, for example in conditions and computed columns.</summary>
    /// <param name="tables">Tables.</param>
    /// <returns>Functions in order.</returns>
    internal List<ScriptEntry> TakeNeeded(IReadOnlyList<ScriptTable> tables)
    {
        var needed = new List<ScriptEntry>();
        foreach (var table in tables)
        {
            foreach (var sql in Expressions(table.Stored))
            {
                foreach (var name in Calls(sql))
                {
                    Visit(name, needed, false);
                }
            }
        }

        return needed;
    }

    /// <summary>Takes all entries that have no place yet.</summary>
    /// <returns>Views and functions in order.</returns>
    internal List<ScriptEntry> TakeRest()
    {
        var rest = new List<ScriptEntry>(_entries.Count);
        foreach (var entry in _entries)
        {
            Visit(entry, rest, true);
        }

        return rest;
    }

    /// <summary>Lists the parts of a table that can call functions.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Expressions and statements.</returns>
    private static IEnumerable<string> Expressions(TableModel table)
    {
        yield return table.Definition ?? string.Empty;
        foreach (var column in table.Columns)
        {
            yield return column.Default ?? string.Empty;
            yield return column.Computed ?? string.Empty;
        }

        foreach (var check in table.Checks)
        {
            yield return check.Expression;
        }

        foreach (var index in table.Indexes)
        {
            yield return index.Definition ?? string.Empty;
        }
    }

    /// <summary>Lists the names before parentheses.</summary>
    /// <param name="sql">Expression or statement.</param>
    /// <returns>Names of functions, and others that are no functions.</returns>
    private static IEnumerable<string> Calls(string sql)
    {
        var tokens = StoredToken.Read(sql);
        for (var index = 1; index < tokens.Count; index++)
        {
            if (tokens[index].IsSymbol(StoredToken.Open) && tokens[index - 1].IsName)
            {
                yield return tokens[index - 1].Text;
            }
        }
    }

    /// <summary>Places the entries with a name.</summary>
    /// <param name="name">Name without a schema.</param>
    /// <param name="sorted">Destination.</param>
    /// <param name="withViews">Whether views can be placed.</param>
    private void Visit(string name, List<ScriptEntry> sorted, bool withViews)
    {
        if (!_named.TryGetValue(name, out var entries))
        {
            return;
        }

        foreach (var entry in entries)
        {
            Visit(entry, sorted, withViews);
        }
    }

    /// <summary>Places an entry after those that it uses.</summary>
    /// <param name="entry">View or function.</param>
    /// <param name="sorted">Destination.</param>
    /// <param name="withViews">Whether views can be placed.</param>
    private void Visit(ScriptEntry entry, List<ScriptEntry> sorted, bool withViews)
    {
        if ((entry.View is not null && !withViews) || !_visited.Add(entry))
        {
            return;
        }

        foreach (var token in StoredToken.Read(entry.Definition ?? string.Empty))
        {
            if (token.IsName)
            {
                Visit(token.Text, sorted, withViews);
            }
        }

        sorted.Add(entry);
    }
}
