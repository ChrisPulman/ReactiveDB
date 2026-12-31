// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Lists the stored objects of extensions, also when their extension is missing.</summary>
/// <param name="definitions">Captured catalog.</param>
/// <param name="capture">Captured activation state.</param>
internal sealed class SqlExtensionObjects(SqlDefinitions definitions, ExtensionStatementCapture? capture) : ISqlSource
{
    /// <summary>Public columns.</summary>
    private static readonly SqlMetadata Metadata = new("extension_name object_name storage_version payload_bytes available");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    SqlResult ISqlSource.Query(Match statement, SqlCatalog catalog, CancellationToken cancellationToken) => Metadata.Bind(Rows(), statement, cancellationToken);

    /// <summary>Resolves the extension relations.</summary>
    /// <param name="name">Relation name.</param>
    /// <param name="capture">Captured activation state.</param>
    /// <param name="definitions">Captured catalog.</param>
    /// <returns>Relation, or null for another name.</returns>
    internal static ISqlSource? Resolve(string name, ExtensionStatementCapture? capture, SqlDefinitions definitions)
    {
        if (name.Equals("information_schema.extensions", StringComparison.OrdinalIgnoreCase))
        {
            return capture?.Catalog ?? new SqlExtensionCatalog([]);
        }

        return name.Equals("information_schema.extension_objects", StringComparison.OrdinalIgnoreCase) ? new SqlExtensionObjects(definitions, capture) : null;
    }

    /// <summary>Reads metadata without payloads.</summary>
    /// <returns>Rows in extension and object order.</returns>
    private IEnumerable<object?[]> Rows()
    {
        foreach (var stored in definitions.ExtensionObjects.Values)
        {
            yield return [stored.ExtensionName, stored.ObjectName, stored.Version, stored.Payload.Length, capture?.Reads(stored) ?? false];
        }
    }
}
