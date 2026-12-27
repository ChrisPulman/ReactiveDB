// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes captured relation dependencies without executing definitions.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Dependent and referenced relation identities.</summary>
    private static readonly SqlMetadata DependenciesMetadata = new(
        "database_name schema_name object_name object_oid referenced_database_name referenced_schema_name referenced_object_name referenced_object_oid dependency_type");

    /// <summary>Reads stored source identifiers without executing definitions.</summary>
    /// <param name="entry">Captured relation.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Declared dependency names.</returns>
    private static IEnumerable<string> DependencyNames(ITableState entry, CancellationToken token)
    {
        if (entry is SqlView view)
        {
            var matches = SqlNesting.Sources(view.Definition);
            for (var index = 0; index < matches.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var sourceName = matches[index].Groups[SqlDependencyGroups.ViewSourceGroup].Value;
                if (sourceName.Length != 0)
                {
                    yield return sourceName;
                }
            }
        }

        if (entry is SqlTable table)
        {
            foreach (var reference in table.Layout.References)
            {
                token.ThrowIfCancellationRequested();
                yield return reference.Parent;
            }
        }
    }

    /// <summary>Enumerates references supported by stored relation metadata.</summary>
    /// <param name="token">Cancellation token.</param>
    /// <returns>View source and foreign key edges.</returns>
    private IEnumerable<object?[]> DependenciesRows(CancellationToken token)
    {
        var relations = new List<(string Name, ITableState Entry, long Id)>(tables.Count);
        var identities = new Dictionary<string, (string Name, long Id)>(tables.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var relation in Relations(token))
        {
            token.ThrowIfCancellationRequested();
            relations.Add(relation);
            identities.Add(relation.Name, (relation.Name, relation.Id));
        }

        foreach (var (name, entry, id) in relations)
        {
            token.ThrowIfCancellationRequested();
            HashSet<string>? emitted = null;
            foreach (var reference in DependencyNames(entry, token))
            {
                token.ThrowIfCancellationRequested();
                if (!identities.TryGetValue(reference, out var identity))
                {
                    continue;
                }

#if NET11_0_OR_GREATER
                emitted ??= [with(StringComparer.OrdinalIgnoreCase)];
#else
                emitted ??= new(StringComparer.OrdinalIgnoreCase);
#endif
                if (!emitted.Add(identity.Name))
                {
                    continue;
                }

                var local = SqlSchemaNames.Present(name);
                var target = SqlSchemaNames.Present(identity.Name);
                yield return [Catalog, local.Schema, local.Name, id, Catalog, target.Schema, target.Name, identity.Id, entry is SqlView ? "VIEW" : "FOREIGN KEY"];
            }
        }
    }
}
