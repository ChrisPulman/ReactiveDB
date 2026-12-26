// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Holds ordinal build payloads in memory or in fixed-stride checksummed spill blocks.</summary>
/// <param name="resources">Statement resource account.</param>
/// <param name="names">Build payload names in projection order.</param>
internal sealed class SqlIntegerJoinRows(SqlQueryResources? resources, string[] names) : IDisposable
{
    /// <summary>Tag and integer bits per encoded cell.</summary>
    private const int CellBytes = 1 + sizeof(long);

    /// <summary>Tag used to preserve a BIGINT payload's CLR type.</summary>
    private const byte BigIntTag = 2;

    /// <summary>Share of the query budget available to retain build payloads before spill.</summary>
    private const int RetainedBudgetDivisor = 3;

    /// <summary>Conservative charge for a projected row, its array and boxed values.</summary>
    private readonly long _rowCharge = 64 + (40L * names.Length);

    /// <summary>Encoded bytes per projected row.</summary>
    private readonly int _rowBytes = checked(CellBytes * names.Length);

    /// <summary>Original build rows retained while they fit.</summary>
    private readonly List<Row> _rows = [];

    /// <summary>Shared field map for spill outputs.</summary>
    private Dictionary<string, int>? _ordinals;

    /// <summary>File that owns the packed build rows.</summary>
    private SqlSpillFile? _file;

    /// <summary>Write staging area, otherwise the currently decoded block buffer.</summary>
    private byte[] _block = [];

    /// <summary>Number of bytes in the current write block.</summary>
    private int _written;

    /// <summary>Number of rows in a full block.</summary>
    private int _blockRows;

    /// <summary>Most recently read block number.</summary>
    private int _cached = -1;

    /// <summary>Retained memory charged to this operator.</summary>
    private long _reserved;

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            _file?.Dispose();
        }
        finally
        {
            resources?.Release(_reserved);
        }
    }

    /// <summary>Retains a row, switching to packed spill when the memory allowance is exhausted.</summary>
    /// <param name="row">Build payload.</param>
    /// <param name="token">Statement cancellation.</param>
    internal void Add(Row row, CancellationToken token)
    {
        if (_file is null)
        {
            if (resources is null
                || (_reserved + _rowCharge <= resources.MemoryBudgetBytes / RetainedBudgetDivisor && resources.TryReserve(_rowCharge)))
            {
                _reserved += _rowCharge;
                _rows.Add(row);
                return;
            }

            BeginSpill(resources, token);
        }

        Write(row, token);
    }

    /// <summary>Flushes a partial spill block at the end of the build.</summary>
    /// <param name="token">Statement cancellation.</param>
    internal void Complete(CancellationToken token)
    {
        if (_written != 0)
        {
            Flush(token);
        }
    }

    /// <summary>Reads a retained or spilled build row by its ordinal.</summary>
    /// <param name="ordinal">Build row location.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Original SQL values and CLR types.</returns>
    internal Row Read(int ordinal, CancellationToken token)
    {
        if (_file is null)
        {
            return _rows[ordinal];
        }

        var block = ordinal / _blockRows;
        if (block != _cached)
        {
            _block = _file.ReadFixedBlock(block, _blockRows * _rowBytes, token);
            _cached = block;
        }

        var offset = (ordinal % _blockRows) * _rowBytes;
        var values = new object?[names.Length];
        for (var column = 0; column < values.Length; column++, offset += CellBytes)
        {
            var bits = BinaryPrimitives.ReadInt64LittleEndian(_block.AsSpan(offset + 1, sizeof(long)));
            values[column] = _block[offset] switch
            {
                0 => null,
                1 => (object)(int)bits,
                _ => bits,
            };
        }

        return new SqlOutputRow(_ordinals!, values);
    }

    /// <summary>Converts the retained prefix to bounded spill blocks.</summary>
    /// <param name="account">Statement resource account.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="InvalidOperationException">The spill block cannot fit under the memory budget.</exception>
    private void BeginSpill(SqlQueryResources account, CancellationToken token)
    {
        const int blockBudgetDivisor = 16;
        const int maximumBlockRows = 256;
        _blockRows = (int)Math.Clamp(account.MemoryBudgetBytes / (blockBudgetDivisor * (long)_rowBytes), 1, maximumBlockRows);
        var length = _blockRows * _rowBytes;
        var charge = (long)length + length + _rowCharge;
        if (!account.TryReserve(charge))
        {
            throw new InvalidOperationException("Integer join exceeded query_memory_bytes before buffering a spill block.");
        }

        _reserved += charge;
        _block = new byte[length];
        var ordinals = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var column = 0; column < names.Length; column++)
        {
            ordinals.Add(names[column], column);
        }

        _ordinals = ordinals;
        _file = new(account, length);
        foreach (var row in _rows)
        {
            token.ThrowIfCancellationRequested();
            Write(row, token);
        }

        var released = _rows.Count * _rowCharge;
        _rows.Clear();
        _rows.Capacity = 0;
        account.Release(released);
        _reserved -= released;
    }

    /// <summary>Packs the next row in encounter order and flushes a full block.</summary>
    /// <param name="row">Build payload.</param>
    /// <param name="token">Statement cancellation.</param>
    private void Write(Row row, CancellationToken token)
    {
        foreach (var name in names)
        {
            var value = row[name];
            _block[_written] = value switch { null => 0, int => 1, _ => BigIntTag };
            BinaryPrimitives.WriteInt64LittleEndian(
                _block.AsSpan(_written + 1, sizeof(long)),
                Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture));
            _written += CellBytes;
        }

        if (_written == _block.Length)
        {
            Flush(token);
        }
    }

    /// <summary>Writes all rows currently packed in the block.</summary>
    /// <param name="token">Statement cancellation.</param>
    private void Flush(CancellationToken token)
    {
        _file!.WriteBlock(_block.AsSpan(0, _written), token);
        _written = 0;
    }
}
