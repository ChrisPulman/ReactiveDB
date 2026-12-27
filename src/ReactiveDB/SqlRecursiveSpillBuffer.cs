// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Retains a small replayable relation in memory and packs larger relations into query-owned storage.</summary>
/// <param name="resources">Statement resource account.</param>
/// <param name="names">Bound output column layout.</param>
internal sealed class SqlRecursiveSpillBuffer(SqlQueryResources resources, string[] names) : IDisposable, IAsyncEnumerable<Row>
{
    /// <summary>Fraction of statement memory retained per in-memory relation.</summary>
    private const int RetentionDivisor = 16;

    /// <summary>Allowance for list slot and spare capacity.</summary>
    private const int ListSlotsPerRow = 2;

    /// <summary>Room for a writer block and its temporary encoded row.</summary>
    private const int WriterBuffers = 2;

    /// <summary>Bounded retained prefix before promotion.</summary>
    private readonly List<Row> _rows = [];

    /// <summary>Maximum packed frame capacity, leaving room for concurrent recursive relations.</summary>
    private readonly int _blockBytes = (int)Math.Clamp(resources.MemoryBudgetBytes / 128, 64, 65_536);

    /// <summary>Measures packed rows before they are admitted.</summary>
    private readonly SqlSortEntryCodec.Meter _meter = new();

    /// <summary>Retained row and writer workspace reservation.</summary>
    private long _reserved;

    /// <summary>Owned packed relation after promotion.</summary>
    private SqlPackedSpill? _spill;

    /// <summary>Gets the number of admitted rows.</summary>
    internal int Count { get; private set; }

    /// <inheritdoc/>
    public async IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default)
    {
        foreach (var row in Read(cancellationToken))
        {
            yield return row;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _spill?.Dispose();
        _spill = null;
        _meter.Dispose();
        _rows.Clear();
        _rows.TrimExcess();
        resources.Release(_reserved);
        _reserved = 0;
    }

    /// <summary>Appends a row in encounter order, promoting the retained prefix when necessary.</summary>
    /// <param name="row">Accepted recursive row.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">The packed row exceeds the memory allowance.</exception>
    internal void Add(Row row, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var entry = Pack(row, Count);
        var size = _meter.Measure(entry);
        var charge = SqlSortEntryCodec.EstimateCharge(size) + (ListSlotsPerRow * IntPtr.Size);
        if (_spill is null && charge <= (resources.MemoryBudgetBytes / RetentionDivisor) - _reserved && resources.TryReserve(charge))
        {
            _reserved += charge;
            _rows.Add(row);
            Count = checked(Count + 1);
            return;
        }

        if (size > _blockBytes - sizeof(int))
        {
            throw new InvalidOperationException("A replayed spill row exceeds query_memory_bytes.");
        }

        if (_spill is null)
        {
            Promote(token);
        }

        _spill!.Append(entry, token);
        Count = checked(Count + 1);
    }

    /// <summary>Follows admitted rows through promotion with a separately charged cursor workspace.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows in encounter order.</returns>
    /// <exception cref="InvalidOperationException">The statement cannot reserve reader workspace.</exception>
    internal IEnumerable<Row> Read(CancellationToken token)
    {
        var position = 0;
        while (position < _rows.Count)
        {
            token.ThrowIfCancellationRequested();
            yield return _rows[position];
            position++;
        }

        if (_spill is null)
        {
            yield break;
        }

        var workspace = _blockBytes + SqlSortEntryCodec.EstimateCharge(_blockBytes);
        if (!resources.TryReserve(workspace))
        {
            throw new InvalidOperationException("Recursive replay exceeded query_memory_bytes.");
        }

        try
        {
            foreach (var entry in _spill.ReadIndependent(token))
            {
                // Promotion copied the prefix already returned by this reader.
                if (entry.Position < position)
                {
                    continue;
                }

                var values = (object?[])entry.Payload!;
                var row = new Dictionary<string, object?>(names.Length, StringComparer.OrdinalIgnoreCase);
                for (var i = 0; i < names.Length; i++)
                {
                    row[names[i]] = values[i];
                }

                yield return row;
            }
        }
        finally
        {
            resources.Release(workspace);
        }
    }

    /// <summary>Creates a compact value-only entry using the bound column order.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="position">Encounter position.</param>
    /// <returns>Serializable entry.</returns>
    private SqlSortEntry Pack(Row row, int position)
    {
        var values = new object?[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            values[i] = row[names[i]];
        }

        return new(position, [], values);
    }

    /// <summary>Transfers the prefix to packed storage while reserving encoding and writer workspace.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">The statement cannot reserve writer workspace.</exception>
    private void Promote(CancellationToken token)
    {
        var workspace = WriterBuffers * (long)_blockBytes;
        if (!resources.TryReserve(workspace))
        {
            throw new InvalidOperationException("Replay storage exceeded query_memory_bytes.");
        }

        _reserved += workspace;
        _spill = new(resources, _blockBytes);
        for (var i = 0; i < _rows.Count; i++)
        {
            _spill.Append(Pack(_rows[i], i), token);
        }

        _rows.Clear();
        _rows.TrimExcess();
        resources.Release(_reserved - workspace);
        _reserved = workspace;
    }
}
