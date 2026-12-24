// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Groups equality keys by partition scope and ordered field identifiers.</summary>
/// <param name="resolve">File-specific field mapping.</param>
internal sealed class IcebergEqualityIndex(Func<string, int, IReadOnlyList<string>?> resolve)
{
    /// <summary>Maximum number of equality rows admitted per scan.</summary>
    private const long MaximumRows = 1_000_000;

    /// <summary>Distinct field sets within each scope.</summary>
    private readonly Dictionary<(IcebergPartition Scope, string Fields), Group> _groups = [];

    /// <summary>Remaining scan budget including duplicate rows.</summary>
    private long _remaining = MaximumRows;

    /// <summary>Tests the disjunction of applicable equality predicates.</summary>
    /// <param name="probes">File-specific probes.</param>
    /// <param name="row">Physical data row.</param>
    /// <returns>Whether any newer key deletes the row.</returns>
    internal static bool Matches(List<Probe>? probes, IReadOnlyDictionary<string, object?> row)
    {
        if (probes is not null)
        {
            foreach (var probe in probes)
            {
                if (probe.Matches(row))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Reserves the declared row count and binds one delete schema.</summary>
    /// <param name="file">Delete file.</param>
    /// <param name="ids">Canonical field order.</param>
    /// <param name="sequence">Delete sequence.</param>
    /// <param name="partition">Partition scope.</param>
    /// <returns>Delete row writer.</returns>
    /// <exception cref="InvalidDataException">The equality delete budget was exceeded.</exception>
    internal Writer Prepare(IcebergDataFile file, int[] ids, long sequence, IcebergPartition partition)
    {
        if (file.RecordCount > _remaining)
        {
            throw new InvalidDataException("Iceberg equality deletes exceed the scan row limit.");
        }

        _remaining -= file.RecordCount;
        var identity = (partition.IsGlobal ? default : partition, string.Join(",", ids));
        ref var slot = ref CollectionsMarshal.GetValueRefOrAddDefault(_groups, identity, out _);
        var group = slot ??= new(ids);
        group.Latest = Math.Max(group.Latest, sequence);
        return new(group, new(file.Path, ids, resolve, true), sequence);
    }

    /// <summary>Binds applicable delete predicates once per data file.</summary>
    /// <param name="path">Data path.</param>
    /// <param name="sequence">Data sequence.</param>
    /// <param name="partition">Data partition.</param>
    /// <returns>Probes or null if no deletes apply.</returns>
    internal List<Probe>? Bind(string path, long sequence, IcebergPartition partition)
    {
        List<Probe>? result = null;
        foreach (var (identity, group) in _groups)
        {
            if (group.Latest <= sequence || (!identity.Scope.IsGlobal && !identity.Scope.Equals(partition)))
            {
                continue;
            }

            result ??= [];
            result.Add(new(group, new(path, group.Ids, resolve, false), sequence));
        }

        return result;
    }

    /// <summary>Equality keys sharing the same field order.</summary>
    /// <param name="ids">Canonical identifiers.</param>
    internal sealed class Group(int[] ids)
    {
        /// <summary>Gets the field identifiers.</summary>
        internal int[] Ids { get; } = ids;

        /// <summary>Gets the highest delete sequence for each key.</summary>
        internal Dictionary<IcebergEqualityKey, long> Keys { get; } = [];

        /// <summary>Gets or sets the latest sequence in this group.</summary>
        internal long Latest { get; set; }
    }

    /// <summary>Materializes immutable delete keys in the canonical field order.</summary>
    /// <param name="group">Target key set.</param>
    /// <param name="binding">Delete field paths.</param>
    /// <param name="sequence">Delete sequence.</param>
    internal sealed class Writer(Group group, IcebergEqualityBinding binding, long sequence)
    {
        /// <summary>Retains the newest occurrence of a delete key.</summary>
        /// <param name="row">Decoded delete row.</param>
        internal void Add(IReadOnlyDictionary<string, object?> row)
        {
            var cells = new object?[group.Ids.Length];
            binding.Read(row, cells);
            var key = new IcebergEqualityKey(cells);
            if (!group.Keys.TryGetValue(key, out var previous) || sequence > previous)
            {
                group.Keys[key] = sequence;
            }
        }
    }

    /// <summary>Reuses a single lookup buffer for the lifetime of the data file.</summary>
    /// <param name="group">Applicable key set.</param>
    /// <param name="binding">Data field paths.</param>
    /// <param name="sequence">Data sequence.</param>
    internal sealed class Probe(Group group, IcebergEqualityBinding binding, long sequence)
    {
        /// <summary>Scratch values, never inserted into the index.</summary>
        private readonly object?[] _cells = new object?[group.Ids.Length];

        /// <summary>Checks whether a newer delete matches this row.</summary>
        /// <param name="row">Decoded data row.</param>
        /// <returns>Whether the row is deleted.</returns>
        internal bool Matches(IReadOnlyDictionary<string, object?> row)
        {
            binding.Read(row, _cells);
            return group.Keys.TryGetValue(new(_cells), out var latest) && latest > sequence;
        }
    }
}
