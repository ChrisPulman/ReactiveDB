// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;

namespace ReactiveDB.UI.Features.Design;

/// <summary>Asks where a new entry belongs and what its name is.</summary>
internal static class PlaceFields
{
    /// <summary>Name of the entry.</summary>
    internal const string NameField = "name";

    /// <summary>Schema of the entry.</summary>
    internal const string SchemaField = "schema";

    /// <summary>Creates the fields. The schema is asked for only when there is a choice.</summary>
    /// <param name="place">Where the entry can be created.</param>
    /// <param name="name">Suggested name.</param>
    /// <returns>The fields.</returns>
    internal static List<FormField> Create(DesignPlace place, string name = "")
    {
        var fields = new List<FormField> { FormField.Text(NameField, "Name", name) with { IsRequired = true } };
        if (place.Schemas.Count > 1)
        {
            fields.Add(FormField.Choice(SchemaField, "Schema", SqlList.Map(place.Schemas, static schema => new FormChoice(schema, schema))));
        }

        return fields;
    }

    /// <summary>Reads the place of the entry.</summary>
    /// <param name="place">Where the entry can be created.</param>
    /// <param name="kind">Kind of entry.</param>
    /// <param name="values">Answers.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static CatalogItem Read(DesignPlace place, CatalogKind kind, FormValues values) => place.Item(kind, values.Text(NameField).Trim(), values.Text(SchemaField));
}
