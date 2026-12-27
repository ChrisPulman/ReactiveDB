// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Explicit local SQL registration for Iceberg metadata files.</summary>
public static partial class IcebergTable
{
    /// <summary>Creates an iceberg_scan decoder with explicit SQL columns and an optional snapshot.</summary>
    /// <param name="columns">Ordered SQL declarations.</param>
    /// <param name="snapshotId">Snapshot identifier, or null for current.</param>
    /// <returns>A managed reader. References below the table location resolve inside the directory that contains the metadata directory,
    /// so a moved table stays readable. Other references resolve relative to the metadata file directory.
    /// Declared <c>_row_id</c> and <c>_last_updated_sequence_number</c> columns select the row lineage of a version 3 table.</returns>
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns, long? snapshotId)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var options = new IcebergReadOptions
        {
            HasSqlValues = true,
            IncludeRowId = columns.ContainsKey(IcebergProjection.RowIdName),
            IncludeLastUpdatedSequenceNumber = columns.ContainsKey(IcebergProjection.LastUpdatedName),
        };
        return SqlManagedRecords.Create(columns, (context, token) => ReadSqlRecords(context, snapshotId, options, token));
    }

    /// <summary>Creates an iceberg_scan reader for the current snapshot.</summary>
    /// <param name="columns">Ordered SQL declarations.</param>
    /// <returns>A managed reader.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static SqlFileReader CreateSqlReader(IReadOnlyDictionary<string, string> columns) => CreateSqlReader(columns, null);

    /// <summary>Opens every manifest and data resource through the SQL grant.</summary>
    /// <param name="context">Granted input context.</param>
    /// <param name="snapshotId">Requested snapshot.</param>
    /// <param name="options">Lineage columns selected by the SQL declaration.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Visible table records.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadSqlRecords(
        SqlFileReaderContext context,
        long? snapshotId,
        IcebergReadOptions options,
        [EnumeratorCancellation] CancellationToken token)
    {
        IcebergSnapshot? snapshot;
        await using (var metadata = context.Open())
        {
            snapshot = await ReadSnapshotAsync(metadata, snapshotId, token).ConfigureAwait(false);
        }

        if (snapshot is null)
        {
            yield break;
        }

        ValueTask<Stream> Resolve(string path, CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            return ValueTask.FromResult(context.Open(Relocate(path, snapshot.Location, context.Path)));
        }

        await foreach (var record in ReadAsync(snapshot, options, Resolve, token).WithCancellation(token).ConfigureAwait(false))
        {
            yield return record;
        }
    }

    /// <summary>Maps a path below the recorded table location to the directory that now contains the table.</summary>
    /// <param name="path">Path from table metadata.</param>
    /// <param name="location">Recorded table location.</param>
    /// <param name="metadata">Validated path of the metadata file.</param>
    /// <returns>The mapped path, which the caller opens through the grant.</returns>
    private static string Relocate(string path, string? location, string metadata)
    {
        var directory = Path.GetDirectoryName(metadata);
        var prefix = $"{Local(location ?? string.Empty).TrimEnd('/')}/";
        var target = Local(path);
        return Path.GetFileName(directory) == "metadata" && prefix.Length > 1 && target.StartsWith(prefix, StringComparison.Ordinal)
            ? Path.Combine(Path.GetDirectoryName(directory)!, target[prefix.Length..])
            : path;
    }

    /// <summary>Gives the two spellings of a local file URI the same form.</summary>
    /// <param name="location">Recorded location.</param>
    /// <returns>The location with a single slash after the file scheme.</returns>
    private static string Local(string location)
    {
        const string longForm = "file:///";
        return location.StartsWith(longForm, StringComparison.Ordinal) ? $"file:/{location[longForm.Length..]}" : location;
    }
}
