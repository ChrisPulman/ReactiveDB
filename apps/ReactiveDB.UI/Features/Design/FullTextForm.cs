// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Creates, uses and removes the word search of a ReactiveDB table.</summary>
internal static class FullTextForm
{
    /// <summary>Whether the index is removed.</summary>
    private const string RemoveField = "remove";

    /// <summary>Columns with text.</summary>
    private const string ColumnsField = "columns";

    /// <summary>Words to find.</summary>
    private const string WordsField = "words";

    /// <summary>Whether capital letters matter.</summary>
    private const string CaseField = "case";

    /// <summary>Whether accents matter.</summary>
    private const string AccentsField = "accents";

    /// <summary>Whether other forms of a word are found.</summary>
    private const string FormsField = "forms";

    /// <summary>Words that are not indexed.</summary>
    private const string IgnoredField = "ignored";

    /// <summary>Table with words that are not indexed.</summary>
    private const string IgnoredTableField = "ignoredTable";

    /// <summary>Title of the message for tables that cannot have the index.</summary>
    private const string Impossible = "Search words";

    /// <summary>Creates, replaces or removes the index of a table.</summary>
    /// <param name="target">Selected table.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        if (await ReadAsync(target) is { } table)
        {
            _ = await EditAsync(target, table);
        }
    }

    /// <summary>Asks for words and shows the rows that have them.</summary>
    /// <param name="target">Selected table.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task SearchAsync(CommandTarget target)
    {
        if (await ReadAsync(target) is not { } state || (!state.Exists && !await EditAsync(target, state)))
        {
            return;
        }

        var table = state.Table;
        var item = table.Item;
        var fields = new[] { FormField.Text(WordsField, "Words") with { IsRequired = true, Placeholder = "red bicycle" } };
        var values = await FormDialog.ShowAsync(target.Shell, new($"Search words in {item.Name}", "Search", fields)
        {
            Text = "Finds the rows with all of these words, best matches first. Write OR between words to accept any of them.",
            Sql = Write,
        });
        if (values is not null)
        {
            // An editor only opens its text, but whoever searches wants the rows.
            target.Shell.OpenEditor!(target.Source, Write(values), $"Search {item.Name}");
            (target.Shell.Pages.Current as QueryPage)?.Query.Run();
        }

        string Write(FormValues current) => $"{FullTextIndex.Search(item, table.RowKey[0], current.Text(WordsField).Trim())};";
    }

    /// <summary>Reads the table, whether it has the index, and the tables with words.</summary>
    /// <param name="target">Selected table.</param>
    /// <returns>What was read, or null when the table cannot have the index.</returns>
    private static async Task<FullTextState?> ReadAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, (NativeSession)target.Source, target.Relation!);
        var (succeeded, result) = await shell.Work.RunAsync($"Reading {item.Name}", async token =>
        {
            var table = await session.DescribeAsync(item, token).ConfigureAwait(false);
            var exists = await FullTextIndex.ExistsAsync(session, item, token).ConfigureAwait(false);
            return new FullTextState(table, exists, await FullTextIndex.WordTablesAsync(session, token).ConfigureAwait(false));
        });
        if (!succeeded || result is null)
        {
            return null;
        }

        if (result.Table.RowKey.Count != 1)
        {
            await shell.Dialogs.MessageAsync(Impossible, $"{item.Name} needs a primary key with one column, so that each match belongs to one row. Add it in the structure of the table first.");
            return null;
        }

        if (Texts(result.Table).Count == 0)
        {
            await shell.Dialogs.MessageAsync(Impossible, $"{item.Name} has no text columns.");
            return null;
        }

        return result;
    }

    /// <summary>Shows the dialog for the index.</summary>
    /// <param name="target">Selected table.</param>
    /// <param name="state">Its definition and index.</param>
    /// <returns>Whether the table has the index afterwards.</returns>
    private static async Task<bool> EditAsync(CommandTarget target, FullTextState state)
    {
        var (table, exists, _) = state;
        var item = table.Item;
        var removes = false;
        var form = new ObjectForm(target.Source, $"Word search of {item.Name}", exists ? "Change index" : "Create index", Fields(state), Write)
        {
            Text = exists
                ? "This table has an index of its words. The database does not tell its columns and options, so choose all of them again."
                : "An index of the words finds the best matching rows. It follows every change of the rows, which makes changes slower.",
            Before = item,
            Done = values => values.Flag(RemoveField) ? $"Deleted the word search of {item.Name}." : $"{(exists ? "Changed" : "Created")} the word search of {item.Name}.",
        };
        return await form.ShowAsync(target.Shell) is not null && !removes;

        IReadOnlyList<DesignStep> Write(FormValues values)
        {
            removes = values.Flag(RemoveField);
            var step = removes
                ? FullTextIndex.Drop(item)
                : FullTextIndex.Create(item, table.RowKey[0], values.Columns(ColumnsField), Options(values));
            return [step];
        }
    }

    /// <summary>Creates the questions about the index.</summary>
    /// <param name="state">Table and index.</param>
    /// <returns>The fields.</returns>
    private static List<FormField> Fields(FullTextState state)
    {
        List<FormField> fields = state.Exists ? [FormField.Check(RemoveField, "Delete the index")] : [];
        var choices = SqlList.Map(Texts(state.Table), static column => new FormChoice(column.Name, null, column.Type, true));
        fields.AddRange(
        [
            FormField.Columns(ColumnsField, "Search in", choices) with { IsRequired = true, IsVisible = Stays },
            FormField.Check(FormsField, "Find other forms of English words") with { IsVisible = Stays, Help = "A search for run then also finds runs and running." },
            FormField.Text(IgnoredField, "Ignore these words") with
            {
                IsVisible = static values => Stays(values) && values.Text(IgnoredTableField).Length == 0,
                Placeholder = "the a and of",
                Help = state.WordTables.Count == 0
                    ? "Frequent words that say little about a row. They can also come from a table that has only one column, with one word in each row."
                    : "Frequent words that say little about a row.",
            },
        ]);
        if (state.WordTables.Count != 0)
        {
            fields.Add(FormField.Choice(IgnoredTableField, "Ignore the words of a table", [new("(none)", string.Empty), .. SqlList.Map(state.WordTables, static name => new FormChoice(name))]) with
            {
                IsVisible = static values => Stays(values) && values.Text(IgnoredField).Length == 0,
                Help = "Each row holds one word. The index takes a copy, so change the index again after you change these words.",
            });
        }

        fields.Add(FormField.Check(CaseField, "Capital letters matter") with { IsVisible = Stays });
        fields.Add(FormField.Check(AccentsField, "Accents matter") with { IsVisible = Stays });
        return fields;

        static bool Stays(FormValues values) => !values.Flag(RemoveField);
    }

    /// <summary>Reads how words are indexed.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>The options.</returns>
    private static FullTextOptions Options(FormValues values) =>
        new(values.Flag(CaseField), values.Flag(AccentsField), values.Flag(FormsField), values.Text(IgnoredField)) { IgnoredTable = values.Text(IgnoredTableField) };

    /// <summary>Lists the columns with text.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The columns.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static List<ColumnModel> Texts(TableModel table) =>
        DesignEdits.Without(table.Columns, static column => TypeMeaning.Shape(column.Type).Family is not TypeFamily.Text);
}
