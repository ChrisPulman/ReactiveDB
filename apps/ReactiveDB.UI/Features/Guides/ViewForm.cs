// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Guides;

/// <summary>Stores a query as a view.</summary>
internal static class ViewForm
{
    /// <summary>Value name of the view.</summary>
    private const string NameId = "name";

    /// <summary>Asks for a name and creates the view.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Source.</param>
    /// <param name="sql">Query without a trailing semicolon.</param>
    /// <param name="suggestion">Suggested name.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task SaveAsync(AppShell shell, GuideSource source, string sql, string suggestion)
    {
        var schema = source.Flavor is SqlFlavor.Native ? NativeNames.DefaultSchema : null;
        var name = FormField.Text(NameId, "Name of the view", SqlName.Simple(suggestion, "question")) with
        {
            IsRequired = true,
            Help = "A view keeps the question, not the rows. It always shows current data and can be used like a table.",
        };
        var spec = new FormSpec("Save as view", "Create view", [name])
        {
            Session = source.Session,
            Sql = Write,
            Loss = State.WorkRequest.Repeat,
            Submit = (values, _, token) => source.Session.ExecuteAsync(Write(values), token).AsTask(),
        };
        if (await FormDialog.ShowAsync(shell, spec) is not { } result)
        {
            return;
        }

        shell.Work.Report($"View {result.Text(NameId)} created");
        await shell.RefreshAsync(source.Session);

        string Write(FormValues values) => source.Dialect.Script(source.Dialect.Create(Model(values, schema, sql)));
    }

    /// <summary>Describes the view.</summary>
    /// <param name="values">Values of the form.</param>
    /// <param name="schema">Schema, or null for the usual one.</param>
    /// <param name="sql">Query.</param>
    /// <returns>The definition.</returns>
    private static TableModel Model(FormValues values, string? schema, string sql) =>
        new(new(CatalogKind.View, values.Text(NameId), schema), [], [], [], [], []) { Definition = sql };
}
