// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Files;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>The forms of an import: how the data is read, and where it goes.</summary>
internal static class ImportForms
{
    /// <summary>Delimiter field.</summary>
    private const string Delimiter = "delimiter";

    /// <summary>Header field.</summary>
    private const string Header = "header";

    /// <summary>Field that shows the rare options.</summary>
    private const string More = "more";

    /// <summary>Encoding field.</summary>
    private const string Encoding = "encoding";

    /// <summary>Field with the skipped lines.</summary>
    private const string Skip = "skip";

    /// <summary>Quote field.</summary>
    private const string Quote = "quote";

    /// <summary>Field with the text for missing values.</summary>
    private const string NullText = "null-text";

    /// <summary>Field with the way of writing dates and numbers.</summary>
    private const string Culture = "culture";

    /// <summary>Field with a range of cells.</summary>
    private const string Range = "range";

    /// <summary>Field that chooses between a new and an existing table.</summary>
    private const string Into = "into";

    /// <summary>Schema field.</summary>
    private const string Schema = "schema";

    /// <summary>Field with the name of a new table.</summary>
    private const string Table = "table";

    /// <summary>Field with the existing table.</summary>
    private const string Existing = "existing";

    /// <summary>Mode field.</summary>
    private const string Mode = "mode";

    /// <summary>Field with the treatment of damaged rows.</summary>
    private const string Errors = "errors";

    /// <summary>Field that keeps the keys and indexes of a table.</summary>
    private const string Keys = "keys";

    /// <summary>Text of the tab character.</summary>
    private const string Tab = "Tab";

    /// <summary>Value that includes damaged rows in a list.</summary>
    private const string SkipErrors = "skip";

    /// <summary>Describes how rows are read.</summary>
    /// <param name="item">Selected rows.</param>
    /// <param name="changed">Receives the values.</param>
    /// <returns>Form.</returns>
    internal static FormSpec Reading(ImportItem item, Action<FormValues> changed)
    {
        FormField[] cells = item.HasRange ? [FormField.Text(Range, "Cells") with { Placeholder = "All, or a range such as B3:F200" }] : [];
        return new(string.Empty, string.Empty, item.Text is { } text ? TextFields(text) : cells) { Changed = changed };
    }

    /// <summary>Starts a form with the options that the user has already changed.</summary>
    /// <param name="spec">Form with the suggested options.</param>
    /// <param name="before">Options of the earlier form before the changes.</param>
    /// <param name="after">Options of the earlier form.</param>
    /// <returns>Form in which only the changed options differ.</returns>
    internal static FormSpec Keep(FormSpec spec, FormValues before, FormValues after) => spec with
    {
        Fields = Array.ConvertAll([.. spec.Fields], field => Equals(before[field.Id], after[field.Id]) ? field : field with { Default = after[field.Id] }),
    };

    /// <summary>Gets how rows are read.</summary>
    /// <param name="item">Selected rows.</param>
    /// <param name="values">Values of the form.</param>
    /// <returns>Options.</returns>
    /// <exception cref="InputException">The character between the fields is not a single one.</exception>
    internal static ImportReading ReadingOf(ImportItem item, FormValues values) => item.Text is { } text
        ? new(text with
        {
            Delimiter = values.Text(Delimiter) switch
            {
                "" => text.Delimiter,
                [var sign] => sign,
                var name when name.Equals(Tab, StringComparison.OrdinalIgnoreCase) => '\t',
                _ => throw new InputException("Enter one character between the fields, or Tab."),
            },
            HasHeader = values.Flag(Header),
            Encoding = values.Choice<TextEncoding>(Encoding),
            Skip = (int)values.Whole(Skip),
            Quote = values.Choice<char>(Quote),
            NullText = values.Text(NullText),
        })
        : new(null, values.Text(Range).Replace("$", string.Empty, StringComparison.Ordinal));

    /// <summary>Gets how dates and numbers are written.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>The chosen way, or null when it is detected.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ImportCulture? CultureOf(FormValues values) => values.Choice<ImportCulture>(Culture);

    /// <summary>Describes where rows go.</summary>
    /// <param name="session">Destination source.</param>
    /// <param name="target">Selected table, schema or database, or null.</param>
    /// <param name="name">Suggests the name of a new table.</param>
    /// <param name="hasDefinition">Tells whether the rows come from a table with keys and indexes.</param>
    /// <param name="changed">Receives the values.</param>
    /// <returns>Form.</returns>
    internal static FormSpec Destination(IDataSession session, CatalogItem? target, Func<string> name, Func<bool> hasDefinition, Action<FormValues> changed)
    {
        var table = target is { Kind: CatalogKind.Table } ? target : null;
        FormField[] fields =
        [
            FormField.Choice(Into, "Into", new("New table", false), new("Existing table", true)) with { Default = table is not null },
            FormField.EditableChoice(Schema, "Schema") with
            {
                Placeholder = "Default",
                Default = target is { Kind: CatalogKind.Schema or CatalogKind.Database } ? target.Name : table?.Schema ?? string.Empty,
                Load = (_, token) => SchemasAsync(session, token),
                IsVisible = values => !IsExisting(values) && (session.Dialect.Features & DialectFeatures.Schemas) != 0,
            },
            FormField.Text(Table, "Table name") with { IsRequired = true, Suggest = _ => name(), IsVisible = static values => !IsExisting(values) },
            FormField.Check(Keys, "Create keys, checks and indexes", true) with { IsVisible = values => !IsExisting(values) && hasDefinition() },
            FormField.Choice(Existing, "Table") with
            {
                IsRequired = true,
                Default = table,
                Load = (_, token) => TablesAsync(session, table, token),
                IsVisible = IsExisting,
            },
            FormField.Choice(
                Mode,
                "Rows",
                new("Add all rows", ImportMode.Add),
                new("Update existing rows and add new ones", ImportMode.Update),
                new("Add only rows with a new key", ImportMode.AddNew),
                new("Replace all rows of the table", ImportMode.Replace)) with { IsVisible = IsExisting },
            FormField.Choice(Errors, "Rows that do not fit", new("Stop and store nothing", string.Empty), new("Leave them out and list them", SkipErrors)),
        ];
        return new(string.Empty, string.Empty, fields) { Changed = changed };
    }

    /// <summary>Reports whether rows go into an existing table.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Whether a table was chosen.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsExisting(FormValues values) => values.Flag(Into);

    /// <summary>Gets the destination.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Existing or new table, or null when none is chosen.</returns>
    internal static CatalogItem? ItemOf(FormValues values)
    {
        if (IsExisting(values))
        {
            return values.Choice<CatalogItem>(Existing);
        }

        var schema = values.Text(Schema);
        return new(CatalogKind.Table, values.Text(Table), schema.Length == 0 ? null : schema);
    }

    /// <summary>Gets what happens to the destination.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Mode.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ImportMode ModeOf(FormValues values) => IsExisting(values) ? values.Choice<ImportMode>(Mode) : ImportMode.Create;

    /// <summary>Reports whether a new table receives the keys and indexes of its source.</summary>
    /// <param name="values">Values of the destination form.</param>
    /// <returns>Whether they are created.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool KeepsKeys(FormValues values) => values.Flag(Keys);

    /// <summary>Reports whether rows with a problem are left out.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Whether they are left out.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool SkipsErrors(FormValues values) => values.Text(Errors) == SkipErrors;

    /// <summary>Lists the schemas of a source.</summary>
    /// <param name="session">Source.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Choices.</returns>
    internal static async Task<IReadOnlyList<FormChoice>> SchemasAsync(IDataSession session, CancellationToken cancellationToken)
    {
        var choices = new List<FormChoice>();
        await foreach (var item in session.BrowseAsync(null, cancellationToken).ConfigureAwait(false))
        {
            if (item.Kind is CatalogKind.Schema or CatalogKind.Database && !item.IsReadOnly)
            {
                choices.Add(new(item.Name));
            }
        }

        return choices;
    }

    /// <summary>Lists the tables that accept rows.</summary>
    /// <param name="session">Source.</param>
    /// <param name="selected">Table that must be in the list, or null.</param>
    /// <param name="cancellationToken">Stops the work.</param>
    /// <returns>Choices.</returns>
    internal static async Task<IReadOnlyList<FormChoice>> TablesAsync(IDataSession session, CatalogItem? selected, CancellationToken cancellationToken)
    {
        var choices = new List<FormChoice>();
        await foreach (var item in RelationList.ReadAsync(session, null, cancellationToken).ConfigureAwait(false))
        {
            if (item is not { Kind: CatalogKind.Table, IsReadOnly: false })
            {
                continue;
            }

            var isSelected = item.Name == selected?.Name && item.Schema == selected.Schema && item.Database == selected.Database;
            choices.Add(new(item.Schema is null ? item.Name : $"{item.Schema}.{item.Name}", isSelected ? selected : item));
        }

        return choices;
    }

    /// <summary>Describes how a text file is read.</summary>
    /// <param name="text">Detected options.</param>
    /// <returns>Fields.</returns>
    private static FormField[] TextFields(TextOptions text) =>
    [
        FormField.EditableChoice(Delimiter, "Character between fields", FormChoice.From(",", ";", "|", Tab)) with { Default = text.Delimiter == '\t' ? Tab : text.Delimiter.ToString() },
        FormField.Check(Header, "Column names in the first row", text.HasHeader),
        FormField.Check(More, "More options"),
        FormField.Choice(Encoding, "Encoding", new("UTF-8", TextEncoding.Utf8), new("UTF-16", TextEncoding.Utf16), new("Windows (Western)", TextEncoding.Windows)) with
        {
            Default = text.Encoding,
            IsVisible = HasMore,
        },
        FormField.Choice(Culture, "Dates and numbers", Cultures()) with { IsVisible = HasMore },
        FormField.Text(NullText, "Text for missing values", text.NullText) with { Placeholder = "Empty", IsVisible = HasMore },
        FormField.Number(Skip, "Lines to skip at the start", text.Skip) with { IsWhole = true, Minimum = 0, Maximum = int.MaxValue, IsVisible = HasMore },
        FormField.Choice(Quote, "Quote", new("Double quote \"", '"'), new("Single quote '", '\'')) with { Default = text.Quote, IsVisible = HasMore },
    ];

    /// <summary>Lists the ways of writing dates and numbers.</summary>
    /// <returns>Choices.</returns>
    private static FormChoice[] Cultures()
    {
        var choices = new FormChoice[ImportCulture.All.Count + 1];
        choices[0] = new("Detect", string.Empty);
        for (var index = 1; index < choices.Length; index++)
        {
            choices[index] = new(ImportCulture.All[index - 1].Name, ImportCulture.All[index - 1]);
        }

        return choices;
    }

    /// <summary>Reports whether the rare options are visible.</summary>
    /// <param name="values">Values of the form.</param>
    /// <returns>Whether they are visible.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool HasMore(FormValues values) => values.Flag(More);
}
