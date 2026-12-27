// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Lists the state of spatial, vector and collated indexes.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Index state projection.</summary>
    private static readonly SqlMetadata IndexMethodsMetadata = new(
        "schema_name table_name index_name method expression options index_version engine_version status persisted entry_count estimated_bytes declared_recall measured_recall search_breadth");

    /// <summary>Describes whether a query can use an index.</summary>
    /// <param name="index">Index of the current version.</param>
    /// <returns>Status text.</returns>
    private static string Status(SqlMethodIndex index)
    {
        if (index.Definition.Stale)
        {
            return "requires rebuild";
        }

        return index.Pending ? "built on first use" : "ready";
    }

    /// <summary>Lists each index with its version and derived structure.</summary>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Index rows.</returns>
    private IEnumerable<object?[]> IndexMethodsRows(CancellationToken token)
    {
        foreach (var relation in Relations(token))
        {
            foreach (var index in (relation.Entry as SqlTable)?.Methods ?? [])
            {
                token.ThrowIfCancellationRequested();
                var (schema, table) = SqlSchemaNames.Present(relation.Name);
                var definition = index.Definition;
                var graph = (index as SqlVectorIndex)?.Graph;
                yield return
                [
                    schema,
                    table,
                    SqlQuotedNames.Decode(definition.Name),
                    definition.Method,
                    SqlQuotedNames.Restore(definition.Expression),
                    definition.Vector?.Describe(),
                    definition.Version,
                    definition.EngineVersion,
                    Status(index),
                    "definition",
                    index.EntryCount,
                    index.EstimatedBytes,
                    (double?)definition.Vector?.Recall,
                    graph?.Recall,
                    graph?.Breadth,
                ];
            }
        }
    }
}
