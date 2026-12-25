// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Encodes one ORC column into its stripe streams.</summary>
/// <param name="column">Validated column declaration.</param>
/// <param name="budget">Combined stripe bound.</param>
/// <param name="id">Physical identifier.</param>
/// <param name="children">Captured child streams.</param>
internal sealed partial class OrcWriterColumn(OrcColumn column, OrcWriteBudget budget, int id, OrcWriterColumn[] children)
{
    /// <summary>Shared limits.</summary>
    private readonly OrcWriteBudget _budget = budget;

    /// <summary>Validated field declaration.</summary>
    private readonly OrcColumn _column = column;

    /// <summary>Presence bits in logical row order.</summary>
    private readonly OrcOutputStream _present = new(budget);

    /// <summary>Non-null values.</summary>
    private readonly OrcOutputStream _data = new(budget);

    /// <summary>String lengths, decimal scales or timestamp fractions.</summary>
    private readonly OrcOutputStream _secondary = new(budget);

    /// <summary>Whether a presence stream must be published.</summary>
    private bool _nullable;

    /// <summary>Number of elements across non-null collections.</summary>
    private int _elements;

    /// <summary>Whether this column has already consumed its reserved first slot.</summary>
    private bool _started;

    /// <summary>Gets the physical identifier.</summary>
    internal int Id { get; } = id;

    /// <summary>Gets the immutable field properties.</summary>
    internal OrcColumn Column => _column;

    /// <summary>Gets encoders in physical order.</summary>
    internal OrcWriterColumn[] Children { get; } = children;

    /// <summary>Consumes a value before the producer can mutate the row.</summary>
    /// <param name="value">One cell in this column.</param>
    internal void Add(object? value)
    {
        if (_started)
        {
            _budget.Repeat();
        }

        _started = true;
        _present.Bit(value is not null);
        if (value is null)
        {
            _nullable = true;
            return;
        }

        if (Children.Length == 0)
        {
            WriteScalar(value);
            return;
        }

        WriteNested(value);
    }

    /// <summary>Completes the streams and queues payloads in physical byte order.</summary>
    /// <param name="streams">Payload segments.</param>
    internal void Finish(List<(int Column, int Kind, ReadOnlyMemory<byte> Data)> streams)
    {
        const int lengthKind = 2;
        _present.Finish();
        _data.Finish();
        if (_nullable)
        {
            streams.Add((Id, 0, _present.Written));
        }

        if (_column.Kind != OrcColumnKind.Struct)
        {
            streams.Add((Id, _column.Kind is OrcColumnKind.Map or OrcColumnKind.List ? lengthKind : 1, _data.Written));
        }

        foreach (var child in Children)
        {
            child.Finish(streams);
        }

        FinishSecondary(streams);
    }

    /// <summary>Reuses storage after the destination consumed the stripe.</summary>
    internal void Reset()
    {
        foreach (var child in Children)
        {
            child.Reset();
        }

        _elements = 0;
        _started = false;
        _nullable = false;
        _present.Reset();
        _data.Reset();
        _secondary.Reset();
    }

    /// <summary>Queues optional auxiliary streams for scalar data.</summary>
    /// <param name="streams">Output descriptors.</param>
    private void FinishSecondary(List<(int Column, int Kind, ReadOnlyMemory<byte> Data)> streams)
    {
        const int lengthKind = 2;
        const int secondaryKind = 5;
        var kind = _column.Kind switch
        {
            OrcColumnKind.Binary or OrcColumnKind.String => lengthKind,
            OrcColumnKind.Timestamp or OrcColumnKind.TimestampInstant or OrcColumnKind.Decimal => secondaryKind,
            _ => 0,
        };
        if (kind == 0)
        {
            return;
        }

        streams.Add((Id, kind, _secondary.Written));
    }
}
