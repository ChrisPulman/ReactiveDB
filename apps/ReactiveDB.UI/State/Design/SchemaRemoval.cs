// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Model;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Design;

/// <summary>Writes the steps that delete a schema with everything in it for SQL Server, which only deletes an empty one.</summary>
internal static class SchemaRemoval
{
    /// <summary>Reads what a schema contains and orders the steps, so that nothing is deleted while something else uses it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="schema">Schema.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>Ordered steps.</returns>
    internal static async Task<IReadOnlyList<DesignStep>> WriteAsync(IDataSession session, CatalogItem schema, CancellationToken cancellationToken)
    {
        var contents = await ModelContents.ReadAsync(session.Catalog!, schema, null, cancellationToken).ConfigureAwait(false);
        contents = await contents.AddOthersAsync(session.Catalog!, schema, cancellationToken).ConfigureAwait(false);
        var plan = new ScriptPlan(contents, session, new(session.Dialect, session.Adapter));
        var items = new List<CatalogItem>();
        foreach (var table in contents.Others)
        {
            foreach (var key in table.ForeignKeys)
            {
                if (key.Target.Schema == schema.Name)
                {
                    items.Add(CatalogEntries.ForeignKey(table, key));
                }
            }
        }

        AddReversed(items, plan.Entries, static entry => entry.Item);
        foreach (var table in plan.Tables)
        {
            items.AddRange(SqlList.Map(table.Late, key => CatalogEntries.ForeignKey(table.Stored, key)));
        }

        AddReversed(items, plan.Tables, static table => table.Stored.Item);
        AddReversed(items, plan.Functions, static entry => entry.Item);
        AddReversed(items, plan.Sequences, static sequence => sequence.Item);
        items.Add(schema);
        return SqlList.Map(items, session.Dialect.Drop);
    }

    /// <summary>Adds entries in the opposite order of their creation.</summary>
    /// <typeparam name="T">Kind of definition.</typeparam>
    /// <param name="items">Destination.</param>
    /// <param name="created">Definitions, those that others use first.</param>
    /// <param name="select">Finds the entry of a definition.</param>
    private static void AddReversed<T>(List<CatalogItem> items, IReadOnlyList<T> created, Func<T, CatalogItem> select)
    {
        for (var index = created.Count - 1; index >= 0; index--)
        {
            items.Add(select(created[index]));
        }
    }
}
