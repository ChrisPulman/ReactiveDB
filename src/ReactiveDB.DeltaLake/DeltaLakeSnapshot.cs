// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>An immutable Delta transaction-log snapshot for Parquet tables.</summary>
[DebuggerDisplay("Version = {Version}, Files = {_files.Length}")]
public sealed partial class DeltaLakeSnapshot
{
    /// <summary>Live files in ordinal path order.</summary>
    private readonly DeltaFile[] _files;

    /// <summary>Live files indexed by the original log path.</summary>
    private readonly Dictionary<string, DeltaFile> _paths;

    /// <summary>Metadata of the selected version.</summary>
    private readonly DeltaTableMetadata _metadata;

    /// <summary>Initializes a new instance of the <see cref="DeltaLakeSnapshot"/> class.</summary>
    /// <param name="version">Transaction version.</param>
    /// <param name="files">Files with typed partition values.</param>
    /// <param name="metadata">Metadata of the selected version.</param>
    private DeltaLakeSnapshot(long version, DeltaFile[] files, DeltaTableMetadata metadata)
    {
        Version = version;
        _files = files;
        _metadata = metadata;
        var paths = new Dictionary<string, DeltaFile>(files.Length, StringComparer.Ordinal);
        foreach (var file in files)
        {
            paths.Add(file.Path, file);
        }

        _paths = paths;

        ActiveFiles = Array.AsReadOnly(Array.ConvertAll(files, static file => file.Path));
    }

    /// <summary>Gets the inclusive transaction version.</summary>
    public long Version { get; }

    /// <summary>Gets active relative data paths.</summary>
    public IReadOnlyList<string> ActiveFiles { get; }

    /// <summary>Replays contiguous JSON commits from zero through the requested version.</summary>
    /// <param name="version">Inclusive version.</param>
    /// <param name="resolver">Opens caller-owned resources by relative log or data path; returned streams are disposed.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The validated active-file snapshot.</returns>
    /// <exception cref="NotSupportedException">The table requires an unavailable protocol feature.</exception>
    /// <exception cref="FormatException">Initial metadata or protocol is missing.</exception>
    public static async Task<DeltaLakeSnapshot> LoadAsync(long version, Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        ArgumentNullException.ThrowIfNull(resolver);
        return await ReplayAsync(new(), 0, version, null, resolver, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Loads the newest complete checkpoint at or before a version and replays the later JSON commits.</summary>
    /// <param name="version">Inclusive version.</param>
    /// <param name="resolver">Opens caller-owned resources by relative log, checkpoint, sidecar or data path; returned streams are disposed.</param>
    /// <param name="listFiles">Lists the file names in the relative log directory, without directory names. The order is not significant.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The validated active-file snapshot.</returns>
    /// <exception cref="NotSupportedException">The table requires an unavailable protocol feature.</exception>
    /// <exception cref="FormatException">The checkpoint is corrupt, or the log does not contain a required commit.</exception>
    public static async Task<DeltaLakeSnapshot> LoadAsync(
        long version,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<string, CancellationToken, IAsyncEnumerable<string>> listFiles,
        CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(version);
        ArgumentNullException.ThrowIfNull(resolver);
        ArgumentNullException.ThrowIfNull(listFiles);
        var listing = new DeltaLogListing(version);
        await listing.LoadAsync(listFiles("_delta_log", cancellationToken), cancellationToken).ConfigureAwait(false);

        var state = new DeltaLogState();
        if (listing.CheckpointKind != DeltaLogListing.Kind.None)
        {
            await new DeltaCheckpointReader(state, resolver).LoadAsync(listing, cancellationToken).ConfigureAwait(false);
        }

        return await ReplayAsync(state, listing.CheckpointVersion + 1, version, listing, resolver, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads active Parquet rows through a caller resolver.</summary>
    /// <param name="resolver">Resource resolver.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Active rows.</returns>
    public IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(Func<string, CancellationToken, ValueTask<Stream>> resolver, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(resolver);
        return ReadCoreAsync(resolver, null, null, cancellationToken);
    }

    /// <summary>Replays contiguous JSON commits over an initial state.</summary>
    /// <param name="state">Empty or checkpoint state.</param>
    /// <param name="first">First commit.</param>
    /// <param name="version">Last commit.</param>
    /// <param name="listing">Optional available log files.</param>
    /// <param name="resolver">Opens relative log paths.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>The validated snapshot.</returns>
    private static async Task<DeltaLakeSnapshot> ReplayAsync(
        DeltaLogState state,
        long first,
        long version,
        DeltaLogListing? listing,
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        CancellationToken cancellationToken)
    {
        for (var remaining = version - first; remaining >= 0; remaining--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = version - remaining;
            listing?.RequireCommit(current);
            var path = $"{DeltaCheckpointReader.LogDirectory}{current.ToString("D20", CultureInfo.InvariantCulture)}.json";
            await using var stream = await resolver(path, cancellationToken).ConfigureAwait(false);
            await DeltaCheckpointReader.ReadLinesAsync(stream, state.Apply, cancellationToken).ConfigureAwait(false);
            state.CompleteVersion();
        }

        var files = state.GetFiles();
        BindPartitions(files, state.Metadata, cancellationToken);
        return new(version, files, state.Metadata);
    }

    /// <summary>Reads active Parquet files using only the supplied resource resolver.</summary>
    /// <param name="resolver">Opens relative data paths; returned streams are disposed.</param>
    /// <param name="predicate">Optional partition filter.</param>
    /// <param name="schema">Columns of a table without column mapping, or null to keep the columns of each file.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Active data rows in ordinal path order.</returns>
    private async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadCoreAsync(
        Func<string, CancellationToken, ValueTask<Stream>> resolver,
        Func<IReadOnlyDictionary<string, object?>, bool>? predicate,
        DeltaColumn[]? schema,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var file in _files)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (predicate is not null && !predicate(ReadOnlyValues(file.Partitions)))
            {
                continue;
            }

            using var deletions = file.Deletions is null ? null : await file.Deletions.LoadAsync(resolver, cancellationToken).ConfigureAwait(false);
            await using var stream = await resolver(file.Path, cancellationToken).ConfigureAwait(false);
            var columns = _metadata.Mapping is null ? schema : await _metadata.Mapping.BindAsync(stream, cancellationToken).ConfigureAwait(false);
            var reader = new RowReader(file.Partitions, columns, deletions);
            await foreach (var row in Parquet.ReadAsync(stream, cancellationToken).ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (reader.Read(row) is { } record)
                {
                    yield return record;
                }
            }

            deletions?.Complete();
        }
    }

    /// <summary>Converts the physical rows of one file.</summary>
    /// <param name="partition">Typed partition values.</param>
    /// <param name="columns">Bound logical columns, or null for physical names.</param>
    /// <param name="deletions">Optional deleted positions.</param>
    private sealed class RowReader(Dictionary<string, object?>? partition, DeltaColumn[]? columns, RawDeletionCursor? deletions)
    {
        /// <summary>Whether the next row must be compared with the partition names.</summary>
        private bool _validate = partition is not null;

        /// <summary>Converts the next physical row.</summary>
        /// <param name="row">Physical row.</param>
        /// <returns>The logical row, or null when it is deleted.</returns>
        internal IReadOnlyDictionary<string, object?>? Read(IReadOnlyDictionary<string, object?> row)
        {
            if (deletions?.Skip() == true)
            {
                return null;
            }

            var record = columns is null ? row : DeltaColumnMapping.Project(row, columns);
            if (_validate)
            {
                ValidateColumns(record, partition!);
                _validate = false;
            }

            return partition is null ? record : AppendPartition(record, partition);
        }
    }
}
