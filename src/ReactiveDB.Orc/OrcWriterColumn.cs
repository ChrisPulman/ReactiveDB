// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;

namespace ReactiveDB;

/// <summary>Encodes one ORC column into its stripe streams.</summary>
/// <param name="column">Validated column declaration.</param>
/// <param name="budget">Combined stripe bound.</param>
internal sealed partial class OrcWriterColumn(OrcColumn column, OrcWriteBudget budget)
{
    /// <summary>Validated scalar declaration.</summary>
    private readonly OrcColumn _column = column;

    /// <summary>Presence bits in logical row order.</summary>
    private readonly OrcOutputStream _present = new(budget);

    /// <summary>Non-null values.</summary>
    private readonly OrcOutputStream _data = new(budget);

    /// <summary>String lengths, decimal scales or timestamp fractions.</summary>
    private readonly OrcOutputStream _secondary = new(budget);

    /// <summary>Whether a presence stream must be published.</summary>
    private bool _nullable;

    /// <summary>Consumes a value before the producer can mutate the row.</summary>
    /// <param name="value">One cell in this column.</param>
    internal void Add(object? value)
    {
        _present.Bit(value is not null);
        if (value is null)
        {
            _nullable = true;
            return;
        }

        WriteScalar(value);
    }

    /// <summary>Completes the streams and appends descriptors in physical byte order.</summary>
    /// <param name="id">One-based column identifier.</param>
    /// <param name="footer">Stripe metadata.</param>
    /// <param name="streams">Payload segments.</param>
    internal void Finish(int id, ArrayBufferWriter<byte> footer, List<ReadOnlyMemory<byte>> streams)
    {
        const int lengthKind = 2;
        const int secondaryKind = 5;
        _present.Finish();
        _data.Finish();
        if (_nullable)
        {
            OrcStripeWriter.Stream(footer, id, 0, _present.Written.Length);
            streams.Add(_present.Written);
        }

        OrcStripeWriter.Stream(footer, id, 1, _data.Written.Length);
        streams.Add(_data.Written);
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

        OrcStripeWriter.Stream(footer, id, kind, _secondary.Written.Length);
        streams.Add(_secondary.Written);
    }

    /// <summary>Reuses storage after the destination consumed the stripe.</summary>
    internal void Reset()
    {
        _nullable = false;
        _present.Reset();
        _data.Reset();
        _secondary.Reset();
    }
}
