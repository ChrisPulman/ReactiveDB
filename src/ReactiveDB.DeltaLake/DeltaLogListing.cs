// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Finds the commits and the newest complete checkpoint for one version.</summary>
internal sealed class DeltaLogListing
{
    /// <summary>Digits of a version in log file names.</summary>
    private const int VersionDigits = 20;

    /// <summary>Second segment of every checkpoint name.</summary>
    private const string Checkpoint = "checkpoint";

    /// <summary>Digits of a part number in log file names.</summary>
    private const int PartDigits = 10;

    /// <summary>Requested version.</summary>
    private readonly long _version;

    /// <summary>Available commit versions.</summary>
    private readonly HashSet<long> _commits = [];

    /// <summary>Available parts by version and part count.</summary>
    private readonly Dictionary<(long Version, int Parts), HashSet<string>> _parts = [];

    /// <summary>Initializes a new instance of the <see cref="DeltaLogListing"/> class.</summary>
    /// <param name="version">Requested version.</param>
    internal DeltaLogListing(long version) => _version = version;

    /// <summary>Kinds of checkpoint, in order of preference at the same version.</summary>
    internal enum Kind
    {
        /// <summary>No checkpoint is available.</summary>
        None = 0,

        /// <summary>Several Parquet parts.</summary>
        MultiPart = 1,

        /// <summary>A uniquely named checkpoint that can have sidecars.</summary>
        Unique = 2,

        /// <summary>One Parquet file with the classic name.</summary>
        Classic = 3,
    }

    /// <summary>Gets the selected checkpoint kind.</summary>
    internal Kind CheckpointKind { get; private set; }

    /// <summary>Gets the selected checkpoint version, or -1 when none is available.</summary>
    internal long CheckpointVersion { get; private set; } = -1;

    /// <summary>Gets the names of the selected checkpoint files.</summary>
    internal string[] CheckpointFiles { get; private set; } = [];

    /// <summary>Checks that a commit exists.</summary>
    /// <param name="version">Commit version.</param>
    /// <exception cref="FormatException">The commit is not in the log.</exception>
    internal void RequireCommit(long version)
    {
        if (!_commits.Contains(version))
        {
            throw new FormatException(string.Create(CultureInfo.InvariantCulture, $"The Delta log does not contain commit {version} after checkpoint {CheckpointVersion}."));
        }
    }

    /// <summary>Adds every listed file name.</summary>
    /// <param name="names">File names without a directory.</param>
    /// <param name="cancellationToken">Cancellation signal.</param>
    /// <returns>Listing completion.</returns>
    internal async Task LoadAsync(IAsyncEnumerable<string> names, CancellationToken cancellationToken)
    {
        await using var items = names.GetAsyncEnumerator(cancellationToken);
        while (await items.MoveNextAsync().ConfigureAwait(false))
        {
            Add(items.Current);
        }
    }

    /// <summary>Adds one file name. Names that do not belong to the log protocol are ignored.</summary>
    /// <param name="name">File name without a directory.</param>
    private void Add(string name)
    {
        var parts = name.Split('.');
        if (parts[0].Length != VersionDigits || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var version) || version > _version)
        {
            return;
        }

        if (parts is [_, "json"])
        {
            _ = _commits.Add(version);
        }
        else if (parts is [_, Checkpoint, .. var details])
        {
            AddCheckpoint(name, version, details);
        }
    }

    /// <summary>Selects a checkpoint name. Unknown forms are ignored.</summary>
    /// <param name="name">File name.</param>
    /// <param name="version">Checkpoint version.</param>
    /// <param name="details">Name segments after the checkpoint marker.</param>
    private void AddCheckpoint(string name, long version, string[] details)
    {
        var isParquet = details is [.., "parquet"];
        if (isParquet && details.Length == 1)
        {
            Select(version, Kind.Classic, [name]);
        }
        else if (details is [{ Length: PartDigits } part, { Length: PartDigits } count, _] && isParquet)
        {
            AddPart(name, version, part, count);
        }
        else if (details is [var identifier, _] && (isParquet || details[1] == "json") && Guid.TryParseExact(identifier, "D", out _))
        {
            Select(version, Kind.Unique, [name]);
        }
    }

    /// <summary>Records one part and selects the checkpoint when all parts exist.</summary>
    /// <param name="name">File name.</param>
    /// <param name="version">Checkpoint version.</param>
    /// <param name="part">One-based part number.</param>
    /// <param name="count">Number of parts.</param>
    private void AddPart(string name, long version, string part, string count)
    {
        if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            || !int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var total)
            || number < 1
            || number > total)
        {
            return;
        }

        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_parts, (version, total), out _);
        var names = slot ??= [];
        if (!names.Add(name) || names.Count != total)
        {
            return;
        }

        var files = new string[total];
        names.CopyTo(files);
        Array.Sort(files, StringComparer.Ordinal);
        Select(version, Kind.MultiPart, files);
    }

    /// <summary>Keeps the newest checkpoint independently of the listing order.</summary>
    /// <param name="version">Candidate version.</param>
    /// <param name="kind">Candidate kind.</param>
    /// <param name="files">Candidate files.</param>
    private void Select(long version, Kind kind, string[] files)
    {
        var order = (version, kind).CompareTo((CheckpointVersion, CheckpointKind));
        if (order < 0 || (order == 0 && StringComparer.Ordinal.Compare(files[0], CheckpointFiles[0]) >= 0))
        {
            return;
        }

        CheckpointVersion = version;
        CheckpointKind = kind;
        CheckpointFiles = files;
    }
}
