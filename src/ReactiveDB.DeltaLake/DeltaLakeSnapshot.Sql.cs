// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Explicit local SQL registration for Delta table directories.</summary>
public sealed partial class DeltaLakeSnapshot
{
    /// <summary>Creates a delta_scan reader for an explicit table version.</summary>
    /// <param name="columns">Ordered SQL declarations.</param>
    /// <param name="version">Inclusive transaction version. The reader uses the newest complete checkpoint at or before this version.</param>
    /// <returns>A managed reader whose SQL path names the table directory.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The version is negative.</exception>
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns, long version)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        return SqlManagedRecords.Create(columns, (context, token) => ReadSqlRecords(context, version, token));
    }

    /// <summary>Loads the requested version and reads active files inside the same grant.</summary>
    /// <param name="context">Granted directory context.</param>
    /// <param name="version">Requested log version.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Visible table records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlRecords(SqlFileReaderContext context, long version, [EnumeratorCancellation] CancellationToken token)
    {
        ValueTask<Stream> Resolve(string path, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return ValueTask.FromResult(context.OpenTableResource(Uri.UnescapeDataString(path)));
        }

        var snapshot = await LoadAsync(version, Resolve, (directory, cancellation) => ListSqlFiles(context, directory, cancellation), token).ConfigureAwait(false);
        await foreach (var record in snapshot.ReadCoreAsync(Resolve, null, snapshot._metadata.ReadColumns(), token).WithCancellation(token).ConfigureAwait(false))
        {
            yield return record;
        }
    }

    /// <summary>Lists the log directory inside the grant.</summary>
    /// <param name="context">Granted directory context.</param>
    /// <param name="directory">Directory relative to the table.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>File names.</returns>
    private static IAsyncEnumerable<string> ListSqlFiles(SqlFileReaderContext context, string directory, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Array.ConvertAll(new DirectoryInfo(context.Resolve(Path.Combine(context.Path, directory))).GetFiles(), static file => file.Name).ToAsyncEnumerable();
    }
}
