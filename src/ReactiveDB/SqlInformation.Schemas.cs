// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Native schema metadata over a captured catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Visible schema attributes.</summary>
    private static readonly SqlMetadata SchemasMetadata = new("database_name database_oid schema_name schema_oid internal sql");

    /// <summary>Lists the built-in and user-defined schemas in snapshot identifier order.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>One metadata record per schema.</returns>
    /// <exception cref="OperationCanceledException">Enumeration was cancelled.</exception>
    private IEnumerable<object?[]> SchemasRows(CancellationToken token)
    {
        const int informationId = 2;
        const int firstUserSchemaId = 3;
        token.ThrowIfCancellationRequested();
        yield return [Catalog, 0, Schema, 0, false, null];
        token.ThrowIfCancellationRequested();
        yield return [Catalog, 0, SqlSchemaNames.Temporary, 1, false, null];
        token.ThrowIfCancellationRequested();
        yield return [Catalog, 0, "information_schema", informationId, true, null];
        string[] names = [.. definitions.Schemas];
        Array.Sort(names, StringComparer.Ordinal);
        for (var index = 0; index < names.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return [Catalog, 0, names[index], index + firstUserSchemaId, false, null];
        }
    }
}
