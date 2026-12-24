// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using BenchmarkDotNet.Attributes;

namespace ReactiveDB.Benchmarks;

/// <summary>Measures mixed decimal, day-time interval and null IPC encoding and decoding.</summary>
[System.Diagnostics.DebuggerDisplay("Arrow scalar rows = {Rows}, decimal bits = {DecimalBits}")]
[MemoryDiagnoser]
public class ArrowScalarBenchmarks
{
    /// <summary>Physical width of Decimal32.</summary>
    private const int Decimal32Bits = 32;

    /// <summary>Physical width of Decimal64.</summary>
    private const int Decimal64Bits = 64;

    /// <summary>Physical width of Decimal128.</summary>
    private const int Decimal128Bits = 128;

    /// <summary>Physical width of Decimal256.</summary>
    private const int Decimal256Bits = 256;

    /// <summary>Maximum Decimal32 precision.</summary>
    private const int Decimal32Precision = 9;

    /// <summary>Maximum Decimal64 precision.</summary>
    private const int Decimal64Precision = 18;

    /// <summary>Maximum Decimal128 precision.</summary>
    private const int Decimal128Precision = 38;

    /// <summary>Maximum Decimal256 precision.</summary>
    private const int Decimal256Precision = 76;

    /// <summary>Decimal coefficient radix.</summary>
    private const int DecimalRadix = 10;

    /// <summary>Period used to alternate coefficient signs.</summary>
    private const int SignPeriod = 2;

    /// <summary>Divisor used to center interval days around zero.</summary>
    private const int MidpointDivisor = 2;

    /// <summary>Name of the exact decimal column.</summary>
    private const string DecimalColumn = "amount";

    /// <summary>Name of the day-time interval column.</summary>
    private const string IntervalColumn = "interval";

    /// <summary>Name of the entirely null column.</summary>
    private const string NullColumn = "missing";

    /// <summary>Decimal fractional digit count.</summary>
    private const int DecimalScale = 2;

    /// <summary>Frequency of nullable decimal and interval values.</summary>
    private const int NullFrequency = 7;

    /// <summary>Milliseconds between successive interval values.</summary>
    private const int MillisecondStep = 123;

    /// <summary>Schema shared by the prepared input and writer.</summary>
    private static readonly Dictionary<string, Type> Columns = new() { [DecimalColumn] = typeof(ArrowDecimalValue), [IntervalColumn] = typeof(ArrowDayTimeInterval), [NullColumn] = typeof(DBNull) };

    /// <summary>Decimal metadata selected for the current width.</summary>
    private Dictionary<string, ArrowDecimalType> _decimalTypes = [];

    /// <summary>Prepared nullable mixed rows.</summary>
    private IReadOnlyDictionary<string, object?>[] _rows = [];

    /// <summary>Encoded input reused by reader measurements.</summary>
    private byte[] _encoded = [];

    /// <summary>Gets or sets the row count, including a case spanning record batches.</summary>
    [Params(128, 4097)]
    public int Rows { get; set; }

    /// <summary>Gets or sets the physical decimal width in bits.</summary>
    [Params(Decimal32Bits, Decimal64Bits, Decimal128Bits, Decimal256Bits)]
    public int DecimalBits { get; set; }

    /// <summary>Prepares deterministic signed decimals, intervals and nulls.</summary>
    /// <returns>Setup completion.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The decimal width is unsupported.</exception>
    [GlobalSetup]
    public async Task Setup()
    {
        var precision = DecimalBits switch
        {
            Decimal32Bits => Decimal32Precision,
            Decimal64Bits => Decimal64Precision,
            Decimal128Bits => Decimal128Precision,
            Decimal256Bits => Decimal256Precision,
            _ => throw new ArgumentOutOfRangeException(nameof(DecimalBits)),
        };
        _decimalTypes = new() { [DecimalColumn] = new(precision, DecimalScale, DecimalBits) };
        var magnitude = BigInteger.Pow(DecimalRadix, precision - DecimalScale);
        _rows = new IReadOnlyDictionary<string, object?>[Rows];
        for (var index = 0; index < Rows; index++)
        {
            var missing = index % NullFrequency == 0;
            var coefficient = index % SignPeriod == 0 ? magnitude + index : -(magnitude + index);
            _rows[index] = new Dictionary<string, object?>
            {
                [DecimalColumn] = missing ? null : new ArrowDecimalValue(coefficient, DecimalScale),
                [IntervalColumn] = missing ? null : new ArrowDayTimeInterval(index - (Rows / MidpointDivisor), index * MillisecondStep),
                [NullColumn] = null,
            };
        }

        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, _decimalTypes, stream, CancellationToken.None);
        _encoded = stream.ToArray();
    }

    /// <summary>Measures decoding and materializing mixed scalar row dictionaries.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> ReadRows()
    {
        await using var stream = new MemoryStream(_encoded, false);
        return await ArrowIpc.ReadStreamAsync(stream, CancellationToken.None).CountAsync();
    }

    /// <summary>Measures scalar decoding into managed batches.</summary>
    /// <returns>The decoded row count.</returns>
    [Benchmark]
    public async Task<int> ReadBatches()
    {
        await using var stream = new MemoryStream(_encoded, false);
        var count = 0;
        await foreach (var batch in ArrowIpc.ReadBatchesAsync(stream, CancellationToken.None))
        {
            count += batch.Length;
        }

        return count;
    }

    /// <summary>Measures mixed scalar encoding, record batching and stream framing.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public async Task<long> WriteRows()
    {
        await using var stream = new MemoryStream();
        _ = await ArrowIpc.WriteStreamAsync(_rows.ToAsyncEnumerable(), Columns, _decimalTypes, stream, CancellationToken.None);
        return stream.Length;
    }
}
