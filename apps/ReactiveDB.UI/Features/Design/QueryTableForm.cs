// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Creates a table with the columns and rows of a query.</summary>
internal static class QueryTableForm
{
    /// <summary>Query whose result becomes the table.</summary>
    private const string QueryField = "query";

    /// <summary>Whether the rows are copied.</summary>
    private const string RowsField = "rows";

    /// <summary>Shows the dialog and opens the new table.</summary>
    /// <param name="target">Selected source, entry and page.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ShowAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var (succeeded, place) = await shell.Work.RunAsync("Reading the schemas", token => DesignPlace.ReadAsync(session, target.Item, token));
        if (!succeeded)
        {
            return;
        }

        var fields = PlaceFields.Create(place!);
        fields.Add(FormField.MultiLine(QueryField, "Query", QueryOf(target)) with { IsRequired = true, Placeholder = "SELECT * FROM orders WHERE total > 100" });
        fields.Add(FormField.Check(RowsField, "Copy the rows too", true));
        var form = new ObjectForm(session, "New table from a query", "Create table", fields, values => QueryTable.Write(session.Dialect, Item(values), values.Text(QueryField), values.Flag(RowsField)))
        {
            Text = "The table gets the columns of the query, but no keys or checks. You can add them in its structure afterwards.",
            IsWide = true,
            After = Item,
            Done = static values => $"Created {values.Text(PlaceFields.NameField)}.",
        };
        if (await form.ShowAsync(shell) is { } table)
        {
            _ = shell.OpenTable(session, table);
        }

        CatalogItem Item(FormValues values) => PlaceFields.Read(place!, CatalogKind.Table, values);
    }

    /// <summary>Gets the query that a page shows, or one for the selected table.</summary>
    /// <param name="target">Selected source, entry and page.</param>
    /// <returns>The query, or an empty text.</returns>
    internal static string QueryOf(CommandTarget target)
    {
        if (target.Offer is { } offer && ReferenceEquals(offer.Session, target.Session) && offer.Sql.Length != 0)
        {
            return offer.Sql.Trim().TrimEnd(';');
        }

        return target.Relation is { } relation ? $"SELECT * FROM {target.Source.Dialect.Relation(relation)}" : string.Empty;
    }
}
