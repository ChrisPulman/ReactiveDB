// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Asks which columns and nested fields of a Parquet or ORC file are read.</summary>
internal static class ColumnsDialog
{
    /// <summary>Field for the columns.</summary>
    private const string Columns = "columns";

    /// <summary>Field for the use of field numbers.</summary>
    private const string ByNumber = "numbers";

    /// <summary>Asks, adds an entry and opens it.</summary>
    /// <param name="target">Parquet or ORC file.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        if (FileEntries.Relation(target) is not { } relation)
        {
            return;
        }

        var origin = relation.Origin;
        var (succeeded, schema) = await target.Shell.Work.RunAsync($"Reading the columns of {relation.Name}", token => Task.Run(() => ReadAsync(origin, token), token));
        if (!succeeded || schema is null)
        {
            return;
        }

        var fields = new Dictionary<string, SchemaField>(StringComparer.Ordinal);
        foreach (var field in Selectable(schema))
        {
            fields[string.Join('.', field.Path)] = field;
        }

        var hasNumbers = false;
        var choices = new List<FormChoice>(fields.Count);
        foreach (var (name, field) in fields)
        {
            hasNumbers |= field.Id is not null;
            choices.Add(new(name, null, field.Id is { } id ? $"{field.Type}, field {id}" : field.Type));
        }

        const string help = "The result has the columns in the order in which you check and move them.";
        var inputs = new List<FormField> { FormField.Columns(Columns, "Columns", [.. choices]) with { IsRequired = true, Help = help } };
        if (hasNumbers)
        {
            inputs.Add(FormField.Check(ByNumber, "Find the columns by their field numbers") with { Help = "Keeps working when a later file uses other names for the same columns." });
        }

        var spec = new FormSpec($"Read only some columns of {relation.Name}", "Open", inputs)
        {
            Text = "The chosen columns become another entry in the explorer. Only they are read from the file, which is faster for wide tables.",
            Validate = values => Problem(values, fields),
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is { } answer)
        {
            await FileEntries.OpenAsync(target, FileViews.Select(relation, Read(answer, fields)));
        }
    }

    /// <summary>Reads the schema.</summary>
    /// <param name="origin">File.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Fields, each one before the fields inside it.</returns>
    private static async Task<IReadOnlyList<SchemaField>> ReadAsync(FileOrigin origin, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(origin.Path);
        return origin.Kind is FileKind.Orc
            ? await FileSchemas.OrcAsync(stream, cancellationToken).ConfigureAwait(false)
            : await FileSchemas.ParquetAsync(stream, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Leaves out the parts of lists and maps, which can only be read together.</summary>
    /// <param name="fields">All fields, each one before the fields inside it.</param>
    /// <returns>Columns and the fields inside structures.</returns>
    private static List<SchemaField> Selectable(IReadOnlyList<SchemaField> fields)
    {
        var open = new HashSet<string>(StringComparer.Ordinal) { string.Empty };
        var result = new List<SchemaField>(fields.Count);
        foreach (var field in fields)
        {
            if (!open.Contains(Key(field.Path, field.Path.Count - 1)))
            {
                continue;
            }

            result.Add(field);
            if (field.Type.StartsWith("struct", StringComparison.OrdinalIgnoreCase))
            {
                _ = open.Add(Key(field.Path, field.Path.Count));
            }
        }

        return result;
    }

    /// <summary>Joins the start of a path.</summary>
    /// <param name="path">Names.</param>
    /// <param name="count">Number of names.</param>
    /// <returns>A text that no other start has.</returns>
    private static string Key(IReadOnlyList<string> path, int count)
    {
        var names = new List<string>(count);
        for (var index = 0; index < count; index++)
        {
            names.Add(path[index]);
        }

        return string.Join('\0', names);
    }

    /// <summary>Finds a problem in the answer.</summary>
    /// <param name="values">Values of the form.</param>
    /// <param name="fields">Fields by their names.</param>
    /// <returns>The problem, or null.</returns>
    private static string? Problem(FormValues values, Dictionary<string, SchemaField> fields)
    {
        var chosen = values.Columns(Columns);
        foreach (var name in chosen)
        {
            if (values.Flag(ByNumber) && fields[name] is not { Id: not null, Path.Count: 1 })
            {
                return $"{name} cannot be found by a field number. Uncheck it, or uncheck the last option.";
            }

            foreach (var other in chosen)
            {
                if (other.StartsWith($"{name}.", StringComparison.Ordinal))
                {
                    return $"{other} is a part of {name}. Choose one of them.";
                }
            }
        }

        return null;
    }

    /// <summary>Translates the answer.</summary>
    /// <param name="values">Values of the form.</param>
    /// <param name="fields">Fields by their names.</param>
    /// <returns>The fields to read.</returns>
    private static FileFields Read(FormValues values, Dictionary<string, SchemaField> fields)
    {
        var paths = new List<string[]>();
        var numbers = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var name in values.Columns(Columns))
        {
            var field = fields[name];
            paths.Add([.. field.Path]);
            if (field.Id is { } id)
            {
                numbers[name] = id;
            }
        }

        return new([.. paths], values.Flag(ByNumber) ? numbers : null);
    }
}
