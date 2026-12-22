// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Captures catalog metadata for storage reports.</summary>
internal sealed partial class SqlAttachmentRoute
{
    /// <summary>Pins the current catalog and each alias before enumeration.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Catalog metadata in listing order.</returns>
    internal List<(string Name, SqlInformation Source)> StorageCatalogs(CancellationToken token)
    {
        const string source = "information_schema.tables";
        var entries = new List<(string, SqlInformation)>(bindings.Count + 1) { (SqlInformation.Catalog, (SqlInformation)primary.ResolveSource(source)) };
        foreach (var name in bindings.Keys.Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            entries.Add((name, (SqlInformation)Capture(bindings[name]).ResolveSource(source)));
        }

        return entries;
    }
}
