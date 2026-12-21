// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Native catalog database metadata.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Metadata for the embedded catalog.</summary>
    private static readonly SqlMetadata DatabasesMetadata = new("database_name database_oid comment tags internal type readonly");

    /// <summary>Enumerates the embedded database.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>One catalog description.</returns>
    private static IEnumerable<object?[]> DatabasesRows(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        yield return [Catalog, 0, null, null, false, "reactivedb", false];
    }
}
