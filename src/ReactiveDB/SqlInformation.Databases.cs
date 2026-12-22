// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Native catalog database metadata.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Metadata for the embedded catalog.</summary>
    private static readonly SqlMetadata DatabasesMetadata = new("database_name database_oid comment tags internal type readonly");

    /// <summary>Metadata for the database list pragma.</summary>
    private static readonly SqlMetadata DatabaseListMetadata = new("seq name file");

    /// <summary>Enumerates visible databases.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Catalog descriptions in attachment order.</returns>
    private IEnumerable<object?[]> DatabasesRows(CancellationToken token)
    {
        var ordinal = 0;
        foreach (var entry in DatabaseEntries(token))
        {
            yield return [entry.Name, ordinal, null, null, false, "reactivedb", entry.ReadOnly];
            ordinal++;
        }
    }

    /// <summary>Enumerates database names without exposing file paths.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Database list rows in attachment order.</returns>
    private IEnumerable<object?[]> DatabaseListRows(CancellationToken token)
    {
        var ordinal = 0;
        foreach (var entry in DatabaseEntries(token))
        {
            yield return [ordinal, entry.Name, null];
            ordinal++;
        }
    }

    /// <summary>Enumerates the route's databases or the embedded catalog.</summary>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Visible database names and access modes.</returns>
    private IEnumerable<(string Name, bool ReadOnly)> DatabaseEntries(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (Discovery is not { } route)
        {
            yield return (Catalog, false);
            yield break;
        }

        foreach (var entry in route.DatabaseEntries())
        {
            token.ThrowIfCancellationRequested();
            yield return entry;
        }
    }
}
