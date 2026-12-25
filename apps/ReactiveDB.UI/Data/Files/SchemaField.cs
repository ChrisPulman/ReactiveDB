// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>One field of the schema stored in a file.</summary>
/// <param name="Path">Names from the column down to the field.</param>
/// <param name="Type">Type as the format names it.</param>
/// <param name="IsRequired">Whether every row has a value.</param>
/// <param name="Id">Stable identifier, or null.</param>
internal sealed record SchemaField(IReadOnlyList<string> Path, string Type, bool IsRequired = false, int? Id = null)
{
    /// <summary>Column names of a list of fields.</summary>
    private static readonly string[] Columns = ["Field", "Type", "Required", "Field id", "Path"];

    /// <summary>Gets details that only some formats have.</summary>
    internal string Note { get; init; } = string.Empty;

    /// <summary>Gets the name of the field itself.</summary>
    internal string Name => Path.Count == 0 ? string.Empty : Path[^1];

    /// <summary>Writes a schema as a list in which nested fields are indented.</summary>
    /// <param name="fields">Fields, each one before the fields inside it.</param>
    /// <returns>The list.</returns>
    internal static FileList List(IReadOnlyList<SchemaField> fields)
    {
        const int indent = 4;
        var hasNotes = false;
        foreach (var field in fields)
        {
            hasNotes |= field.Note.Length != 0;
        }

        var rows = new object?[fields.Count][];
        for (var index = 0; index < rows.Length; index++)
        {
            var field = fields[index];
            object?[] row =
            [
                $"{new string('\u00A0', Math.Max(0, field.Path.Count - 1) * indent)}{field.Name}",
                field.Type,
                field.IsRequired ? "Yes" : "No",
                field.Id,
                string.Join('.', field.Path),
            ];
            rows[index] = hasNotes ? [.. row, field.Note] : row;
        }

        return new("Schema", hasNotes ? [.. Columns, "Details"] : Columns, rows);
    }
}
