// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Files.Reports;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.DataFiles;

/// <summary>Asks for a value and tells which row groups of a Parquet file can contain it.</summary>
internal static class BloomDialog
{
    /// <summary>Field for the column.</summary>
    private const string Column = "column";

    /// <summary>Field for the value.</summary>
    private const string Value = "value";

    /// <summary>Counted thing.</summary>
    private const string Group = "row group";

    /// <summary>Most row groups that are listed one by one.</summary>
    private const int MaximumListed = 50;

    /// <summary>Asks and shows the answer.</summary>
    /// <param name="target">Parquet file.</param>
    /// <returns>Completion of the test.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        if (FileEntries.Relation(target) is not { } relation)
        {
            return;
        }

        var shell = target.Shell;
        var path = relation.Origin.Path;
        var folder = ((FileSession)target.Source).Folder;
        var (succeeded, columns) = await shell.Work.RunAsync(
            $"Reading the Bloom filters of {relation.Name}",
            token => Task.Run(() => ColumnsAsync(relation, folder, token), token));
        if (!succeeded || columns is null)
        {
            return;
        }

        if (columns.Count == 0)
        {
            await shell.Dialogs.MessageAsync("No Bloom filters", $"{relation.Name} has no Bloom filters, so a value cannot be tested without reading its rows.");
            return;
        }

        IReadOnlyList<bool?> found = [];
        var spec = new FormSpec($"Test a value in {relation.Name}", "Test", [
            FormField.Choice(Column, "Column", FormChoice.From([.. columns])) with { Default = columns[0] },
            FormField.Text(Value, "Value") with { IsRequired = true, Help = "Upper and lower case matter. Write dates like 2026-05-04." },
        ])
        {
            Text = "Bloom filters tell which row groups certainly do not contain a value. The rows are not read.",
            Submit = async (values, _, token) => found = await BloomProbe.TestAsync(path, values.Text(Column), values.Text(Value), token).ConfigureAwait(false),
        };
        if (await FormDialog.ShowAsync(shell, spec) is { } answer)
        {
            await shell.Dialogs.MessageAsync($"{answer.Text(Column)} = {answer.Text(Value)}", Describe(found));
        }
    }

    /// <summary>Finds the columns with filters.</summary>
    /// <param name="relation">Parquet file.</param>
    /// <param name="folder">Opened directory.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Names joined with dots.</returns>
    private static async Task<List<string>> ColumnsAsync(FileRelation relation, string folder, CancellationToken cancellationToken)
    {
        var report = await FileReports.ReadAsync(relation, folder, cancellationToken).ConfigureAwait(false);
        var columns = new List<string>();
        if (Array.Find(report.All, static list => list.Title == ParquetReport.BloomFilters) is not { Load: { } load })
        {
            return columns;
        }

        foreach (var row in (await load(new Progress<string>(), cancellationToken).ConfigureAwait(false)).Rows)
        {
            if (row[0] is string column && !columns.Contains(column))
            {
                columns.Add(column);
            }
        }

        return columns;
    }

    /// <summary>Describes the answer of the filters.</summary>
    /// <param name="found">For each row group whether it can contain the value, or null without a filter.</param>
    /// <returns>Plain sentences.</returns>
    private static string Describe(IReadOnlyList<bool?> found)
    {
        var groups = new List<string>();
        var unknown = 0;
        for (var index = 0; index < found.Count; index++)
        {
            if (found[index] is null)
            {
                unknown++;
            }

            if (found[index] is true)
            {
                groups.Add(index.ToString("N0", CultureInfo.CurrentCulture));
            }
        }

        var listed = string.Join(", ", groups.GetRange(0, Math.Min(groups.Count, MaximumListed)));
        var more = groups.Count > MaximumListed ? " and more" : string.Empty;
        var scope = unknown == 0 ? Group : $"{Group} with a filter";
        var some = groups.Count + unknown == found.Count
            ? $"Every {scope} can contain this value."
            : $"{groups.Count:N0} of {StatusText.Count(found.Count, Group)} can contain this value: {listed}{more}. The other ones certainly do not.";
        var text = groups.Count == 0 ? $"No {scope} contains this value." : some;
        return unknown == 0 ? text : $"{text} {StatusText.Count(unknown, Group)} without a filter can contain it.";
    }
}
