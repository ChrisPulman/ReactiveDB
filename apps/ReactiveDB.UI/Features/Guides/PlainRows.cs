// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Reads a table so that every expression can use its columns. ReactiveDB cannot use names with spaces in windows, in subtotals and after the name of a table.</summary>
internal sealed class PlainRows
{
    /// <summary>Writer of names.</summary>
    private readonly GuideForm _form;

    /// <summary>Read columns.</summary>
    private readonly IReadOnlyList<string> _columns;

    /// <summary>Simple names in the order of the columns, or null when every name can be used as it is.</summary>
    private readonly string[]? _names;

    /// <summary>Initializes a new instance of the <see cref="PlainRows"/> class.</summary>
    /// <param name="form">Form.</param>
    /// <param name="table">Table or view.</param>
    /// <param name="columns">Needed columns, or null for all.</param>
    internal PlainRows(GuideForm form, TableModel table, IReadOnlyList<string>? columns = null)
    {
        _form = form;
        _columns = columns ?? SqlList.Map(table.Columns, static column => column.Name);
        From = form.Source.Dialect.Relation(table.Item);
        if (form.Source.Flavor is not SqlFlavor.Native || AreSimple(_columns))
        {
            return;
        }

        var names = _names = SqlName.SimpleAll(_columns);
        var read = new string[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            read[index] = names[index] == _columns[index] ? form.Read(_columns[index]) : $"{form.Read(_columns[index])} AS {names[index]}";
        }

        From = $"(SELECT {string.Join(SqlList.Comma, read)} FROM {From})";
    }

    /// <summary>Gets the table, or the query that gives simple names to its columns.</summary>
    internal string From { get; }

    /// <summary>Gets a value indicating whether columns have other names than in the table.</summary>
    internal bool IsRenamed => _names is not null;

    /// <summary>Writes every column under its own name.</summary>
    /// <param name="alias">Name of the rows within the statement.</param>
    /// <returns>The first columns of the answer.</returns>
    internal string All(string alias)
    {
        if (_names is null)
        {
            return $"{alias}.*";
        }

        var columns = new string[_names.Length];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = $"{alias}.{_names[index]}{(_names[index] == _columns[index] ? string.Empty : _form.As(_columns[index]))}";
        }

        return string.Join(SqlList.Comma, columns);
    }

    /// <summary>Writes a column in an expression.</summary>
    /// <param name="column">Exact name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Read(string column) => _form.Read(Name(column));

    /// <summary>Writes a chosen column in an expression.</summary>
    /// <param name="values">Values of the form.</param>
    /// <param name="id">Value name.</param>
    /// <returns>The SQL name.</returns>
    /// <exception cref="ArgumentException">No column is chosen.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Value(FormValues values, string id) => Read(_form.Name(values, id));

    /// <summary>Writes a column after the name of the rows and in subtotals, where ReactiveDB accepts no quotes.</summary>
    /// <param name="column">Exact name.</param>
    /// <returns>The SQL name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Bare(string column) => _form.Source.Flavor is SqlFlavor.Native ? Name(column) : _form.Read(column);

    /// <summary>Reports whether no name has spaces, signs or a reserved word.</summary>
    /// <param name="columns">Columns.</param>
    /// <returns>Whether every name can stay.</returns>
    private static bool AreSimple(IReadOnlyList<string> columns)
    {
        foreach (var column in columns)
        {
            if (!SqlName.IsSimple(column))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the name of a column within the statement.</summary>
    /// <param name="column">Exact name.</param>
    /// <returns>The name without quotes.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Name(string column) => _names is null ? column : _names[SqlList.IndexOf(_columns, column, StringComparer.Ordinal)];
}
