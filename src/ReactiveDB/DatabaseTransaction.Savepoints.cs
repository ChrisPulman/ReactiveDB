// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Captures statement boundaries without publishing a version.</summary>
public sealed partial class DatabaseTransaction
{
    /// <summary>Gets a value indicating whether the staged catalog is still the captured one.</summary>
    internal bool Unchanged => _writes.Count == 0 && ReferenceEquals(_originals, Basis.Tables) && ReferenceEquals(Sequences, Basis.Sequences)
        && _definitions == Basis.Definitions;

    /// <summary>Captures the staged catalog and its cumulative transaction changes.</summary>
    /// <returns>Reusable savepoint.</returns>
    internal Savepoint CaptureSavepoint() => new(_originals, CopyWrites(_writes), Sequences, Relations, _definitions);

    /// <summary>Restores a savepoint without mutating its captured state.</summary>
    /// <param name="point">Previously captured savepoint.</param>
    internal void RestoreSavepoint(Savepoint point)
    {
        _originals = point.Originals;
        _writes.Clear();
        _writes.AddRange(CopyWrites(point.Writes));
        _sequences = point.Sequences;
        _cursor = null;
        _owners = null;
        Relations = point.Relations;
        _definitions = point.Definitions;
    }

    /// <summary>Clones mutable staging handles while sharing immutable row and index snapshots.</summary>
    /// <param name="writes">Catalog entries with transaction-local changes.</param>
    /// <returns>Independent staging handles.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Dictionary<string, ITableState> CopyWrites(IEnumerable<KeyValuePair<string, ITableState>> writes)
    {
        var copy = new Dictionary<string, ITableState>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in writes)
        {
            copy.Add(name, value.ForkStaged());
        }

        return copy;
    }

    /// <summary>The staged state at a SQL savepoint.</summary>
    /// <param name="Originals">Base entries not dropped by the script.</param>
    /// <param name="Writes">Staged entries.</param>
    /// <param name="Sequences">Transactional counters.</param>
    /// <param name="Relations">Referential constraint state.</param>
    /// <param name="Definitions">Schemas and macros.</param>
    internal sealed record Savepoint(
        ImmutableDictionary<string, ITableState> Originals,
        Dictionary<string, ITableState> Writes,
        ImmutableDictionary<string, SqlSequence> Sequences,
        ImmutableArray<SqlRelation> Relations,
        SqlDefinitions Definitions);
}
