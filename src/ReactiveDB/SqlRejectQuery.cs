// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Creates the scans of one file query that stores its rejects.</summary>
/// <param name="store">Session store.</param>
/// <param name="queryId">Identifier of the query.</param>
internal sealed class SqlRejectQuery(SqlRejectStore store, long queryId)
{
    /// <summary>Removes this query's retained diagnostics before a COPY attempt is replayed.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Discard() => store.Discard(queryId);

    /// <summary>Starts an execution pass over one file.</summary>
    /// <param name="file">Root-relative file name.</param>
    /// <param name="options">Reader settings after detection.</param>
    /// <param name="names">Column names.</param>
    /// <param name="types">Column types.</param>
    /// <returns>Recorder for the rejects of the pass.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal SqlRejectScan Begin(string file, SqlFileOptions options, string[] names, string?[] types) =>
        new(store, queryId, store.NextScan(), file, options, names, types);
}
