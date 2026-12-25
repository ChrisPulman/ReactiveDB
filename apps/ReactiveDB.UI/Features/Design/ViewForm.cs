// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Creates and changes views.</summary>
internal static class ViewForm
{
    /// <summary>Query of the view.</summary>
    private const string QueryField = "query";

    /// <summary>Whether the rows of the view are stored.</summary>
    private const string StoredField = "stored";

    /// <summary>Asks for a new view and opens it.</summary>
    /// <param name="target">Selected source, entry and page.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task CreateAsync(CommandTarget target)
    {
        var (shell, session) = (target.Shell, target.Source);
        var (_, place) = await shell.Work.RunAsync("Reading the schemas", token => DesignPlace.ReadAsync(session, target.Item, token));
        if (place is null)
        {
            return;
        }

        var fields = PlaceFields.Create(place);
        fields.Add(FormField.MultiLine(QueryField, "Query", QueryTableForm.QueryOf(target)) with { IsRequired = true, Placeholder = "SELECT name, total FROM orders WHERE total > 100" });
        if (session.Dialect == SqlDialects.PostgreSql)
        {
            fields.Add(FormField.Check(StoredField, "Store the rows, and refresh them on request") with
            {
                Help = "A materialized view answers quickly, but shows the rows of its latest refresh. To refresh it, right-click it and select Refresh materialized view….",
            });
        }

        var form = new ObjectForm(session, "New view", "Create view", fields, Steps)
        {
            Text = "A view is a stored query that can be used like a table. It always shows the current rows.",
            IsWide = true,
            After = values => PlaceFields.Read(place, CatalogKind.View, values),
            Done = static values => $"Created {values.Text(PlaceFields.NameField)}.",
        };
        if (await form.ShowAsync(shell) is { } view)
        {
            _ = shell.OpenTable(session, view);
        }

        IReadOnlyList<DesignStep> Steps(FormValues values)
        {
            var item = PlaceFields.Read(place, CatalogKind.View, values);
            _ = session.Dialect.Declared(item.Name);
            var query = QueryTable.Query(values.Text(QueryField));
            var name = session.Dialect.Relation(item);
            return session.Dialect.Create(new TableModel(item, [], [], [], [], []) { Definition = values.Flag(StoredField) ? $"CREATE MATERIALIZED VIEW {name} AS\n{query}" : query });
        }
    }

    /// <summary>Asks for another query of a view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">View.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ChangeAsync(AppShell shell, IDataSession session, CatalogItem item)
    {
        var (_, source) = await shell.Work.RunAsync($"Reading {item.Name}", token => ViewSource.ReadAsync(session, item, token));
        if (source is null)
        {
            return;
        }

        var view = source.View;
        var field = FormField.MultiLine(QueryField, source.IsQuery ? "Query" : "Statement", source.Text) with { IsRequired = true };
        _ = await new ObjectForm(session, $"Change view {item.Name}", "Change view", [field], Steps)
        {
            Text = "Views and functions that use this view may need the same columns as before.",
            IsWide = true,
            Before = item,
            Done = _ => $"Changed {item.Name}.",
        }.ShowAsync(shell);

        IReadOnlyList<DesignStep> Steps(FormValues values)
        {
            var text = values.Text(QueryField).Trim();
            return text == source.Text ? [] : session.Dialect.Alter(view, view with { Definition = source.IsQuery ? QueryTable.Query(text) : text });
        }
    }
}
