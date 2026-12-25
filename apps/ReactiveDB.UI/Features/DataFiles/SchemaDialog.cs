// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Asks for the schema that the rows of an Avro file are converted to.</summary>
internal static class SchemaDialog
{
    /// <summary>Field for the way the schema is given.</summary>
    private const string By = "by";

    /// <summary>Field for names.</summary>
    private const string Names = "names";

    /// <summary>Field for a schema.</summary>
    private const string Json = "json";

    /// <summary>Asks, adds an entry and opens it.</summary>
    /// <param name="target">Avro file.</param>
    /// <returns>Completion of the update.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        if (FileEntries.Relation(target) is not { } relation)
        {
            return;
        }

        var path = relation.Origin.Path;
        var (succeeded, schema) = await target.Shell.Work.RunAsync($"Reading the schema of {relation.Name}", token => Task.Run(() => ReadAsync(path, token), token));
        if (!succeeded || schema is null)
        {
            return;
        }

        FileRelation? converted = null;
        var spec = new FormSpec($"Read {relation.Name} with another schema", "Open", [
            FormField.Choice(
                By,
                "New schema",
                new("Rename, reorder or leave out fields", Names),
                new("Write the schema as JSON", Json, "For other types, default values and nested records")) with { Default = Names },
            FormField.MultiLine(Names, "Fields", string.Join('\n', TopNames(schema))) with
            {
                Help = "One line for each field of the result. Write 'new_name = old_name' to rename a field, and delete a line to leave it out.",
                IsVisible = static values => values.Choice<string>(By) == Names,
            },
            FormField.MultiLine(Json, "Schema", AvroSchema.Format(schema)) with
            {
                Help = "Fields that the file does not have need a default value. Use \"aliases\" for the old names of a field.",
                IsVisible = static values => values.Choice<string>(By) == Json,
            },
        ])
        {
            IsWide = true,
            Text = "The converted rows become another entry in the explorer. The file does not change.",
            Submit = async (values, _, token) => converted = await ConvertAsync(relation, schema, values, token).ConfigureAwait(false),
        };
        if (await FormDialog.ShowAsync(target.Shell, spec) is not null)
        {
            await FileEntries.OpenAsync(target, converted!);
        }
    }

    /// <summary>Reads the schema in the file.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The schema as JSON.</returns>
    private static async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        return (await AvroHeader.ReadAsync(stream, cancellationToken).ConfigureAwait(false)).Schema;
    }

    /// <summary>Lists the fields of the record.</summary>
    /// <param name="schema">Schema as JSON.</param>
    /// <returns>Names.</returns>
    private static List<string> TopNames(string schema)
    {
        var names = new List<string>();
        foreach (var field in AvroSchema.Fields(schema))
        {
            if (field.Path.Count == 1)
            {
                names.Add(field.Name);
            }
        }

        return names;
    }

    /// <summary>Creates the entry and reads its first row, so that a schema that does not fit is explained in the dialog.</summary>
    /// <param name="relation">Avro file.</param>
    /// <param name="schema">Schema in the file.</param>
    /// <param name="values">Values of the form.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The entry.</returns>
    /// <exception cref="InputException">The schema is not JSON.</exception>
    private static async Task<FileRelation> ConvertAsync(FileRelation relation, string schema, FormValues values, CancellationToken cancellationToken)
    {
        FileRelation result;
        try
        {
            result = FileViews.Convert(relation, values.Choice<string>(By) == Json ? values.Text(Json) : AvroSchema.Select(schema, ReadNames(values.Text(Names))));
            await using var rows = FileRows.ReadAsync(result.Origin, cancellationToken).GetAsyncEnumerator(cancellationToken);
            _ = await rows.MoveNextAsync().ConfigureAwait(false);
        }
        catch (JsonException error)
        {
            throw new InputException("The schema is not valid JSON.", error);
        }

        return result;
    }

    /// <summary>Reads the lines of the short form.</summary>
    /// <param name="text">Lines.</param>
    /// <returns>Names in the file with the names in the result.</returns>
    /// <exception cref="InputException">No field is left.</exception>
    private static List<(string Old, string New)> ReadNames(string text)
    {
        var names = new List<(string Old, string New)>();
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = line.IndexOf('=');
            names.Add(separator < 0 ? (line, line) : (line[(separator + 1)..].Trim(), line[..separator].Trim()));
        }

        return names.Count == 0 ? throw new InputException("Write at least one field.") : names;
    }
}
