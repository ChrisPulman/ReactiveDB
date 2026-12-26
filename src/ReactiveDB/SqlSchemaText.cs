// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Renders a changed schema from bound components without rewriting quoted defaults.</summary>
/// <param name="layout">Original schema.</param>
/// <param name="edit">Requested change.</param>
/// <param name="local">Whether the table itself is changing or only its reference target.</param>
internal sealed class SqlSchemaText(SqlLayout layout, SqlAlter edit, bool local)
{
    /// <summary>Matches quoted strings as a unit so their contents are never renamed.</summary>
    internal static readonly Regex Tokens = new(
        @"'(?:[^']|'')*'|\w+\s*\(|\w+",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Builds the declaration in storage order.</summary>
    /// <returns>Declaration accepted by the file and SQL schema readers.</returns>
    internal string Render()
    {
        var fields = new List<string>(layout.Columns.Length);
        foreach (var column in layout.Columns)
        {
            var selected = local && edit.Column.Equals(column.Name, StringComparison.OrdinalIgnoreCase);
            if (!selected || !edit.Parts["remove"].Success)
            {
                fields.Add(Describe(column, selected));
            }
        }

        AddConstraints(fields);
        if (local && edit.Parts["addition"].Success)
        {
            fields.Add(edit.Parts["addition"].Value);
        }

        return string.Join(", ", fields);
    }

    /// <summary>Appends bound constraints after all original columns.</summary>
    /// <param name="fields">Declaration fragments.</param>
    private void AddConstraints(List<string> fields)
    {
        if (layout.Positions.Length != 0)
        {
            AddKey(fields, -1, "PRIMARY KEY", layout.Positions);
        }

        for (var index = 0; index < layout.EmptyIndexes.Length; index++)
        {
            AddKey(fields, index, "UNIQUE", layout.EmptyIndexes[index].Positions);
        }

        foreach (var expression in layout.CheckExpressions)
        {
            var check = local && edit.Parts["rename"].Success ? Tokens.Replace(expression, token => edit.Rename(token.Value)) : expression;
            fields.Add($"CHECK ({check})");
        }

        foreach (var reference in layout.References)
        {
            if (!reference.Parent.Equals(edit.RemovedParent, StringComparison.OrdinalIgnoreCase))
            {
                fields.Add(Reference(reference));
            }
        }
    }

    /// <summary>Preserves declared key names unless the selected key is being dropped.</summary>
    /// <param name="fields">Declaration fragments.</param>
    /// <param name="index">Unique key index or minus one for the primary key.</param>
    /// <param name="kind">Constraint kind.</param>
    /// <param name="positions">Indexed columns.</param>
    private void AddKey(List<string> fields, int index, string kind, int[] positions)
    {
        var prefix = string.Empty;
        if (layout.KeyNames.TryGetValue(index, out var label))
        {
            if (edit.Parts["discard"].Value.Equals(label, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            prefix = $"CONSTRAINT {label} ";
        }

        fields.Add($"{prefix}{kind} ({Names(positions)})");
    }

    /// <summary>Formats a column with its resulting type, nullability and default.</summary>
    /// <param name="column">Source binding.</param>
    /// <param name="selected">Whether its attributes are changing.</param>
    /// <returns>Column declaration.</returns>
    private string Describe(SqlColumn column, bool selected)
    {
        var type = column.Inferred ? string.Empty : column.TypeName;
        var required = column.Required;
        var literal = column.DefaultLiteral;
        if (selected)
        {
            var parts = edit.Parts;
            if (parts[nameof(type)].Success)
            {
                type = parts[nameof(type)].Value;
            }

            if (parts[nameof(required)].Success)
            {
                required = parts[nameof(required)].Value.Equals("SET", StringComparison.OrdinalIgnoreCase);
            }

            if (parts["clear"].Success || parts[nameof(literal)].Success)
            {
                literal = parts[nameof(literal)].Success ? parts[nameof(literal)].Value : null;
            }
        }

        var suffix = required ? " NOT NULL" : string.Empty;
        var value = literal is null ? string.Empty : $" DEFAULT {literal}";
        return $"{Local(column.Name)} {type}{Generation(column.GeneratedExpression)}{suffix}{value}";
    }

    /// <summary>Preserves the generation clause across layout reconstruction.</summary>
    /// <param name="expression">Original expression.</param>
    /// <returns>Clause with any renamed fields.</returns>
    private string Generation(string? expression)
    {
        if (expression is null)
        {
            return string.Empty;
        }

        var text = local && edit.Parts["rename"].Success ? Tokens.Replace(expression, token => edit.Rename(token.Value)) : expression;
        return $" GENERATED ALWAYS AS ({text}) VIRTUAL";
    }

    /// <summary>Resolves a name belonging to the current table.</summary>
    /// <param name="name">Source identifier.</param>
    /// <returns>Resulting identifier.</returns>
    private string Local(string name) => local ? edit.Rename(name) : name;

    /// <summary>Lists key columns in index order.</summary>
    /// <param name="positions">Storage offsets.</param>
    /// <returns>Comma-separated identifiers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private string Names(int[] positions) => string.Join(", ", Array.ConvertAll(positions, position => Local(layout.Columns[position].Name)));

    /// <summary>Distinguishes local fields from referenced fields, including self references.</summary>
    /// <param name="reference">Existing constraint.</param>
    /// <returns>Foreign key clause.</returns>
    private string Reference(SqlReference reference)
    {
        var changed = reference.Parent.Equals(edit.Source, StringComparison.OrdinalIgnoreCase);
        var parent = changed ? edit.Destination : reference.Parent;
        var target = changed ? Array.ConvertAll(reference.Target, edit.Rename) : reference.Target;
        var suffix = target.Length == 0 ? string.Empty : $" ({string.Join(", ", target)})";
        return $"FOREIGN KEY ({string.Join(", ", Array.ConvertAll(reference.Local, Local))}) REFERENCES {parent}{suffix}";
    }
}
