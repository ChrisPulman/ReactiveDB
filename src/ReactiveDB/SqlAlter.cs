// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Parses one schema edit and prepares detached replacements for all affected tables.</summary>
internal sealed class SqlAlter
{
    /// <summary>Named key removal capture.</summary>
    private const string Discard = "discard";

    /// <summary>Capture for a new column or constraint.</summary>
    private const string Addition = "addition";

    /// <summary>Identifier capture for either rename form.</summary>
    private const string RenameGroup = "rename";

    /// <summary>Supported changes to the attributes of an existing column.</summary>
    private const string Attribute =
        @"ALTER\s+(?:COLUMN\s+)?(?<column>\w+)\s+(?:(?:SET\s+(?:DATA\s+)?)?TYPE\s+(?<type>\w+(?:\s*\(\s*\d+(?:\s*,\s*\d+)?\s*\))?(?:\[\])*)(?:\s+USING\s+(?<using>[\s\S]+))?"
        + @"|SET\s+DEFAULT\s+(?<literal>\[[\s\S]*\]|NEXTVAL\s*\(\s*'\w+'\s*\)|'(?:[^']|'')*'|[+-]?\d+(?:\.\d+)?|NULL|TRUE|FALSE)|(?<clear>DROP\s+DEFAULT)|(?<required>SET|DROP)\s+NOT\s+NULL)";

    /// <summary>Column, key and table operations.</summary>
    private static readonly Regex Action = new(
        @"\A(?:RENAME\s+(?:(?:COLUMN\s+)?(?<column>\w+)\s+)?TO\s+(?<rename>\w+)"
        + @"|ADD\s+(?:COLUMN\s+)?(?:IF\s+NOT\s+(?<preserve>EXISTS)\s+)?(?<addition>(?<first>\w+)[\s\S]+)"
        + @"|DROP\s+CONSTRAINT\s+(?:IF\s+(?<optional>EXISTS)\s+)?(?<discard>\w+)"
        + @"|(?<remove>DROP)\s+(?:COLUMN\s+)?(?:IF\s+(?<optional>EXISTS)\s+)?(?<column>\w+)(?:\s+(?<behavior>RESTRICT|CASCADE))?|" + Attribute + @")\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Initializes a new instance of the <see cref="SqlAlter"/> class.</summary>
    /// <param name="name">Table to change.</param>
    /// <param name="action">Single schema edit.</param>
    /// <param name="transaction">Sequence state for backfills.</param>
    /// <exception cref="FormatException">Unrecognized action.</exception>
    internal SqlAlter(string name, string action, DatabaseTransaction transaction)
    {
        var match = Action.Match(action);
        if (!match.Success)
        {
            throw new FormatException("Invalid ALTER TABLE action.");
        }

        Transaction = transaction;
        Parts = match.Groups;
        Source = name;
        Destination = Parts[RenameGroup].Success && !Parts["column"].Success ? Parts[RenameGroup].Value : name;
    }

    /// <summary>Initializes a new instance of the <see cref="SqlAlter"/> class for a cascading parent drop.</summary>
    /// <param name="parent">Parent whose references are being removed.</param>
    /// <param name="transaction">Staged catalog.</param>
    internal SqlAlter(string parent, DatabaseTransaction transaction)
    {
        Transaction = transaction;
        Parts = Match.Empty.Groups;
        Source = parent;
        Destination = parent;
        RemovedParent = parent;
    }

    /// <summary>Gets the parent being dropped, if this edit removes references.</summary>
    internal string? RemovedParent { get; }

    /// <summary>Gets the transaction providing defaults.</summary>
    internal DatabaseTransaction Transaction { get; }

    /// <summary>Gets the original table name.</summary>
    internal string Source { get; }

    /// <summary>Gets the resulting table name.</summary>
    internal string Destination { get; }

    /// <summary>Gets the parsed attributes.</summary>
    internal GroupCollection Parts { get; }

    /// <summary>Gets the name of the existing column, if any.</summary>
    internal string Column => Parts["column"].Value;

    /// <summary>Gets a value indicating whether a rewrite of stored values is needed.</summary>
    internal bool RewritesRows => Parts[Addition].Success || Parts["remove"].Success || Parts["type"].Success || Parts[Discard].Success;

    /// <summary>Resolves the new name of a local column.</summary>
    /// <param name="name">Original name.</param>
    /// <returns>New identifier.</returns>
    internal string Rename(string name) =>
        Parts[RenameGroup].Success && Column.Equals(name, StringComparison.OrdinalIgnoreCase) ? Parts[RenameGroup].Value : name;

    /// <summary>Builds replacement tables and rewrites references to renamed keys.</summary>
    /// <param name="transaction">Staged catalog.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Complete set of replacements.</returns>
    /// <exception cref="InvalidOperationException">Destination already exists.</exception>
    /// <exception cref="KeyNotFoundException">The table does not exist.</exception>
    internal Dictionary<string, SqlTable> Prepare(DatabaseTransaction transaction, CancellationToken token)
    {
        if (!transaction.Contains(Source))
        {
            throw SqlMissingTable.Create(Source);
        }

        var changes = new Dictionary<string, SqlTable>(StringComparer.OrdinalIgnoreCase);
        var table = transaction.Parent(Source);
        if (Skip(table.Layout))
        {
            return changes;
        }

        if (!Source.Equals(Destination, StringComparison.OrdinalIgnoreCase) && transaction.Contains(Destination))
        {
            throw new InvalidOperationException($"Table '{SqlSchemaNames.Display(Destination)}' already exists.");
        }

        changes.Add(Destination, SqlSchemaChange.Build(table, this, true, token));
        if (Parts[RenameGroup].Success)
        {
            foreach (var relation in transaction.Relations)
            {
                if (relation.Parent.Equals(Source, StringComparison.OrdinalIgnoreCase) && !relation.Child.Equals(Source, StringComparison.OrdinalIgnoreCase) && !changes.ContainsKey(relation.Child))
                {
                    changes.Add(relation.Child, SqlSchemaChange.Build(transaction.Parent(relation.Child), this, false, token));
                }
            }
        }

        return changes;
    }

    /// <summary>Validates a named constraint removal.</summary>
    /// <param name="layout">Existing declarations.</param>
    /// <param name="name">Constraint name.</param>
    /// <param name="optional">Allow a missing name.</param>
    /// <returns>Whether to leave the table intact.</returns>
    /// <exception cref="FormatException">Unknown constraint.</exception>
    private static bool SkipConstraint(SqlLayout layout, string name, bool optional)
    {
        foreach (var label in layout.KeyNames.Values)
        {
            if (label.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        return optional ? true : throw new FormatException($"Unknown constraint '{SqlQuotedNames.Decode(name)}'.");
    }

    /// <summary>Checks an addition for multiple fields and existing column names.</summary>
    /// <param name="layout">Existing schema.</param>
    /// <returns>Whether the column is already present.</returns>
    /// <exception cref="FormatException">Multiple declarations.</exception>
    private bool SkipAddition(SqlLayout layout)
    {
        if (SqlGrammar.Split(Parts[Addition].Value).Length != 1)
        {
            throw new FormatException("ADD requires one column or key declaration.");
        }

        return Parts["preserve"].Success && layout.Selectors.ContainsKey(Parts["first"].Value);
    }

    /// <summary>Validates the requested column and detects conditional no-ops.</summary>
    /// <param name="layout">Existing declaration.</param>
    /// <returns>Whether the operation has no effect.</returns>
    /// <exception cref="FormatException">Missing or invalid column.</exception>
    /// <exception cref="InvalidOperationException">Column is required by the schema.</exception>
    private bool Skip(SqlLayout layout)
    {
        if (Parts[Addition].Success)
        {
            return SkipAddition(layout);
        }

        if (Parts[Discard].Success)
        {
            return SkipConstraint(layout, Parts[Discard].Value, Parts["optional"].Success);
        }

        if (Column.Length == 0)
        {
            return false;
        }

        if (!layout.Selectors.ContainsKey(Column))
        {
            return Parts["optional"].Success ? true : throw new FormatException($"Unknown column '{SqlQuotedNames.Decode(Column)}'.");
        }

        if (Parts["remove"].Success && (layout.Columns.Length == 1 || layout.KeyColumns.Contains(Column)))
        {
            throw new InvalidOperationException("Cannot remove the only column or a primary key component.");
        }

        return false;
    }
}
