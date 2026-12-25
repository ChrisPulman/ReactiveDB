// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides.Tasks;

/// <summary>Task that turns JSON documents into columns.</summary>
internal static class DocumentTasks
{
    /// <summary>Value name of the column with the documents.</summary>
    private const string Column = "column";

    /// <summary>Value name of the list whose elements become rows.</summary>
    private const string List = "list";

    /// <summary>Value name of the selected values of a document.</summary>
    private const string Values = "values";

    /// <summary>Value name of the selected values of an element.</summary>
    private const string Items = "items";

    /// <summary>Value name of the columns that stay.</summary>
    private const string Kept = "kept";

    /// <summary>Documents read to find out what they contain.</summary>
    private const int Sampled = 200;

    /// <summary>Values that are selected at first.</summary>
    private const int FirstValues = 20;

    /// <summary>Gets the tasks.</summary>
    internal static IReadOnlyList<GuideTask> All { get; } =
    [
        new("flatten-json", "Read values from JSON documents", "Turns the values within documents into columns, and lists into rows.", GuideTopic.Texts, Fields, Write)
            { Words = "json flatten extract nested array object document" },
    ];

    /// <summary>Describes the choices.</summary>
    /// <param name="form">Form.</param>
    /// <returns>The fields.</returns>
    private static FormField[] Fields(GuideForm form) =>
    [
        form.TableField(ColumnUse.Document),
        form.ColumnField(Column, "Documents in", ColumnUse.Document),
        FormField.Choice(List, "One row for each") with { DependsOn = [GuideForm.Table, Column], Load = (values, token) => ListsAsync(form, values, token) },
        FormField.Columns(Items, "Values of each element") with
        {
            DependsOn = [GuideForm.Table, Column, List],
            IsVisible = static values => GuideForm.Has(values, List),
            Load = (values, token) => ValuesAsync(form, values, values.Text(List), token),
        },
        FormField.Columns(Values, "Values of the document") with { DependsOn = [GuideForm.Table, Column], Load = (values, token) => ValuesAsync(form, values, string.Empty, token) },
        form.ColumnsField(Kept, "Columns that stay", ColumnUse.Key, 1),
    ];

    /// <summary>Reads some documents.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="list">Place of the list whose elements are read, or an empty string.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>What the documents contain.</returns>
    private static async Task<JsonShape> ReadAsync(GuideForm form, FormValues values, string list, CancellationToken cancellationToken)
    {
        if (values.Choice<object>(GuideForm.Table) is null || form.Find(values, Column) is null)
        {
            return new();
        }

        var column = form.Value(values, Column);
        var sql = $"SELECT {form.Parts.Top(Sampled)}{form.Parts.Text(column)} AS document\nFROM {form.From(values)}\nWHERE {column} IS NOT NULL{form.Parts.Limit(Sampled)}";
        var documents = new List<string>();
        var result = await form.Source.Session.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        await foreach (var row in result.Rows!.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            documents.Add(row[0] as string ?? string.Empty);
        }

        return JsonShape.Read(documents, list);
    }

    /// <summary>Lists the lists within the documents.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> ListsAsync(GuideForm form, FormValues values, CancellationToken cancellationToken)
    {
        var shape = await ReadAsync(form, values, string.Empty, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice> { new("document", string.Empty) };
        foreach (var list in shape.Lists)
        {
            choices.Add(new(list == JsonPaths.Root ? "element of the document" : $"element of {list}", list));
        }

        return choices;
    }

    /// <summary>Lists the values within the documents or elements.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <param name="list">Place of the list, or an empty string for the documents.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Choices.</returns>
    private static async Task<IReadOnlyList<FormChoice>> ValuesAsync(GuideForm form, FormValues values, string list, CancellationToken cancellationToken)
    {
        var shape = await ReadAsync(form, values, list, cancellationToken).ConfigureAwait(false);
        var choices = new List<FormChoice>();
        foreach (var (path, isNumber) in shape.Values)
        {
            form.Numbers[$"{list}|{path}"] = isNumber;
            choices.Add(new(path, path, isNumber ? "number" : "text") { IsChecked = choices.Count < FirstValues });
        }

        return choices;
    }

    /// <summary>Writes the query.</summary>
    /// <param name="form">Form.</param>
    /// <param name="values">Values.</param>
    /// <returns>The query.</returns>
    /// <exception cref="ArgumentException">No value is selected.</exception>
    private static GuideScript Write(GuideForm form, FormValues values)
    {
        var table = form.Model(values);
        var kept = GuideForm.Selected(values, Kept);
        var document = form.Name(values, Column);
        var rows = new PlainRows(form, table, [document, .. kept]);
        var column = $"{JsonSql.Rows}.{rows.Bare(document)}";
        var list = values.Text(List);
        var json = new JsonSql(form.Parts);
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var columns = new List<string>();
        foreach (var name in kept)
        {
            _ = names.Add(name);
            columns.Add($"{JsonSql.Rows}.{rows.Bare(name)}{form.As(name)}");
        }

        var fixedColumns = columns.Count;
        foreach (var path in values.Columns(Values))
        {
            columns.Add($"{json.Value(column, path, IsNumber(form, string.Empty, path))}{form.As(Unique(names, path == JsonPaths.Root ? "value" : path))}");
        }

        var source = string.Empty;
        if (list.Length != 0)
        {
            var items = SqlList.Map(values.Columns(Items), path => (path, IsNumber(form, list, path)));
            (source, var expressions) = json.Unfold(column, list, items);
            for (var index = 0; index < items.Length; index++)
            {
                var path = items[index].path;
                columns.Add($"{expressions[index]}{form.As(Unique(names, path == JsonPaths.Root ? "element" : path))}");
            }
        }

        if (columns.Count == fixedColumns)
        {
            throw new ArgumentException($"Select at least one value. When none is offered, {document} has no JSON documents.");
        }

        var each = list.Length == 0 ? $"document in {document}" : $"element of {(list == JsonPaths.Root ? document : list)}";
        var sql = $"SELECT {string.Join(",\n    ", columns)}\nFROM {rows.From} AS {JsonSql.Rows}{source}";
        return new($"One row for each {each}, with its values as columns.", sql) { Order = "ORDER BY 1", Reads = [table] };
    }

    /// <summary>Reports whether a value was always a number.</summary>
    /// <param name="form">Form.</param>
    /// <param name="list">Place of the list, or an empty string.</param>
    /// <param name="path">Place of the value.</param>
    /// <returns>Whether to return numbers.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsNumber(GuideForm form, string list, string path) => form.Numbers.TryGetValue($"{list}|{path}", out var isNumber) && isNumber;

    /// <summary>Makes the name of a column different from the earlier ones.</summary>
    /// <param name="names">Names in use. The new name is added.</param>
    /// <param name="wanted">Preferred name.</param>
    /// <returns>A free name.</returns>
    private static string Unique(HashSet<string> names, string wanted)
    {
        var name = wanted.Replace("\"", string.Empty, StringComparison.Ordinal);
        for (var suffix = 2; !names.Add(name); suffix++)
        {
            name = $"{wanted}_{suffix}";
        }

        return name;
    }
}
