// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Creates schemas, which MySQL calls databases.</summary>
internal static class SchemaForm
{
    /// <summary>Asks for a new schema.</summary>
    /// <param name="target">Selected source and entry.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task CreateAsync(CommandTarget target)
    {
        var session = target.Source;
        var database = target.Item is { IsReadOnly: false } item ? item.Database : null;
        var noun = Noun(session);
        _ = await new ObjectForm(session, $"New {noun}", $"Create {noun}", [FormField.Text(PlaceFields.NameField, "Name") with { IsRequired = true }], values =>
            session.Dialect.Create(new SchemaObject(new(CatalogKind.Schema, values.Text(PlaceFields.NameField).Trim(), null, null, database))))
        {
            Text = $"A {noun} keeps tables that belong together apart from others.",
            Done = static values => $"Created {values.Text(PlaceFields.NameField)}.",
        }.ShowAsync(target.Shell);
    }

    /// <summary>Gets the word that the source uses.</summary>
    /// <param name="session">Source, or null.</param>
    /// <returns>The word.</returns>
    internal static string Noun(IDataSession? session) => session?.Dialect == SqlDialects.MySql ? "database" : "schema";
}
