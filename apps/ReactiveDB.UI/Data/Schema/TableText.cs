// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Writes the parts of a table definition that every source spells alike.</summary>
/// <param name="name">Formats a declared name.</param>
/// <param name="relation">Formats a table name.</param>
internal sealed class TableText(Func<string, string> name, Func<CatalogItem, string> relation)
{
    /// <summary>Separator between the parts of a table.</summary>
    private const string Line = ",\n    ";

    /// <summary>Default action, which some sources use in place of RESTRICT.</summary>
    private const string NoAction = "NO ACTION";

    /// <summary>Accepted reference actions.</summary>
    private static readonly string[] Actions = [NoAction, "RESTRICT", "CASCADE", "SET NULL", "SET DEFAULT"];

    /// <summary>Gets a value indicating whether checks and references can have names.</summary>
    internal bool NamesChecks { get; init; } = true;

    /// <summary>Gets the function that names the table of a reference, or null when it is named like any other.</summary>
    internal Func<CatalogItem, string>? Target { get; init; }

    /// <summary>Gets a value indicating whether references accept RESTRICT.</summary>
    internal bool Restricts { get; init; } = true;

    /// <summary>Changes whether a column rejects missing values.</summary>
    /// <param name="change">Start of the statement, ending with the column name.</param>
    /// <param name="column">Requested column.</param>
    /// <returns>The step. Every row is checked when a value becomes required.</returns>
    internal static DesignStep Requirement(string change, ColumnModel column) =>
        new($"{change} {(column.Required ? "SET" : "DROP")} NOT NULL", DesignText.Required(column), column.Required);

    /// <summary>Joins declared names.</summary>
    /// <param name="names">Names.</param>
    /// <returns>The list without parentheses.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Names(IReadOnlyList<string> names) => SqlList.Join(names, name);

    /// <summary>Writes a primary key or unique constraint.</summary>
    /// <param name="key">Key.</param>
    /// <returns>The clause.</returns>
    internal string Key(KeyModel key) => $"{Prefix(key.Name)}{(key.IsPrimary ? "PRIMARY KEY" : "UNIQUE")}{(key.Method is null ? null : $" {key.Method}")} ({Names(key.Columns)})";

    /// <summary>Writes a row condition.</summary>
    /// <param name="check">Condition.</param>
    /// <returns>The clause.</returns>
    internal string Check(CheckModel check) => $"{Prefix(NamesChecks ? check.Name : null)}CHECK ({check.Expression.Trim()})";

    /// <summary>Writes a reference.</summary>
    /// <param name="key">Reference.</param>
    /// <returns>The clause.</returns>
    internal string ForeignKey(ForeignKeyModel key)
    {
        var text = new StringBuilder($"{Prefix(NamesChecks ? key.Name : null)}FOREIGN KEY ({Names(key.Columns)}) REFERENCES {(Target ?? relation)(key.Target)}");
        if (key.TargetColumns.Count != 0)
        {
            _ = text.Append(" (").Append(Names(key.TargetColumns)).Append(')');
        }

        return text.Append(Action(" ON DELETE ", key.OnDelete)).Append(Action(" ON UPDATE ", key.OnUpdate)).ToString();
    }

    /// <summary>Writes a new table.</summary>
    /// <param name="table">Entry to create.</param>
    /// <param name="columns">Column definitions.</param>
    /// <param name="keys">Keys that the columns do not declare.</param>
    /// <param name="checks">Row conditions.</param>
    /// <param name="references">References.</param>
    /// <returns>The statement.</returns>
    internal string Create(
        CatalogItem table,
        IReadOnlyList<string> columns,
        IReadOnlyList<KeyModel> keys,
        IReadOnlyList<CheckModel> checks,
        IReadOnlyList<ForeignKeyModel> references)
    {
        string[] parts = [.. columns, .. SqlList.Map(keys, Key), .. SqlList.Map(checks, Check), .. SqlList.Map(references, ForeignKey)];
        return $"CREATE TABLE {relation(table)} (\n    {string.Join(Line, parts)}\n)";
    }

    /// <summary>Writes the parts of an index.</summary>
    /// <param name="index">Index.</param>
    /// <param name="table">Table that owns the columns.</param>
    /// <param name="expression">Formats a part that is not a column, or throws when the source accepts only columns.</param>
    /// <returns>The list without parentheses.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Parts(IndexModel index, TableModel table, Func<string, string> expression) => SqlList.Join(IndexOrder.Read(index), part =>
    {
        var (text, direction) = IndexPart.Parse(part);
        return (table.Column(text) is null ? expression(text) : name(text)) + direction;
    });

    /// <summary>Writes the start of a named clause.</summary>
    /// <param name="constraint">Constraint name, or null.</param>
    /// <returns>The start, empty without a name.</returns>
    private string Prefix(string? constraint) => string.IsNullOrEmpty(constraint) ? string.Empty : $"CONSTRAINT {name(constraint)} ";

    /// <summary>Writes a reference action.</summary>
    /// <param name="prefix">Event.</param>
    /// <param name="action">Action, or null for the default.</param>
    /// <returns>The clause, empty for the default.</returns>
    /// <exception cref="ArgumentException">The source cannot do what is asked. The message can be shown as it is.</exception>
    private string Action(string prefix, string? action)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            return string.Empty;
        }

        var accepted = Array.Find(Actions, item => item.Equals(action.Trim(), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException($"{action} is not a reference action.");
        return accepted is NoAction || (!Restricts && accepted is "RESTRICT") ? string.Empty : prefix + accepted;
    }
}
