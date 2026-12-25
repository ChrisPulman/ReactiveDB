// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using ReactiveDB.UI.Data.Editing;

namespace ReactiveDB.UI.Data.Admin;

/// <summary>Counts equal rows of two states of a table without a key. A changed row counts as removed and added.</summary>
internal sealed class RowBag
{
    /// <summary>Bytes kept of each hash. Two different rows with the same 128 bits are practically impossible.</summary>
    private const int HashBytes = 16;

    /// <summary>Hash of each row and how often it occurs in the older state more than in the newer one. Hashes need little memory for large tables.</summary>
    private readonly Dictionary<Guid, long> _rows = [];

    /// <summary>Compares two states.</summary>
    /// <param name="before">Older state.</param>
    /// <param name="after">Newer state.</param>
    /// <param name="table">Quoted table.</param>
    /// <param name="cancellationToken">Stops the queries.</param>
    /// <returns>Added and removed rows.</returns>
    internal static async Task<CompareCounts> CompareAsync(DatabaseSnapshot before, DatabaseSnapshot after, string table, CancellationToken cancellationToken)
    {
        var bag = new RowBag();
        await bag.AddAsync(before, table, 1, cancellationToken).ConfigureAwait(false);
        await bag.AddAsync(after, table, -1, cancellationToken).ConfigureAwait(false);
        long added = 0;
        long removed = 0;
        foreach (var count in bag._rows.Values)
        {
            removed += Math.Max(count, 0);
            added -= Math.Min(count, 0);
        }

        return new(0, 0, added, removed, 0);
    }

    /// <summary>Counts the rows of one state.</summary>
    /// <param name="snapshot">State.</param>
    /// <param name="table">Quoted table.</param>
    /// <param name="weight">One for the older state and minus one for the newer one.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Completion of the read.</returns>
    private async Task AddAsync(DatabaseSnapshot snapshot, string table, int weight, CancellationToken cancellationToken)
    {
        var rows = ResultSet.FromNamed(snapshot.QuerySql($"SELECT * FROM {table}", cancellationToken), cancellationToken).Rows;
        await foreach (var row in rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            var text = string.Join('\u001F', Array.ConvertAll(row, static value => value is null ? "\0" : CellText.Format(value)));
            var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
            CollectionsMarshal.GetValueRefOrAddDefault(_rows, new(hash.AsSpan(0, HashBytes)), out _) += weight;
        }
    }
}
