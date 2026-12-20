// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks that vector encodings, capacities and selections are transparent (OPTIMIZER-07).</summary>
public sealed class VectorRepresentationTests
{
    /// <summary>Expected SUM(x).</summary>
    private const long ExpectedSum = 4;

    /// <summary>Expected COUNT(x).</summary>
    private const long ExpectedCount = 2;

    /// <summary>Times each row is selected in the repeated-selection case.</summary>
    private const int Repeat = 2;

    /// <summary>Largest value of the column.</summary>
    private const long Three = 3;

    /// <summary>The OPTIMIZER-07 column: 1, NULL, 3.</summary>
    private static readonly long?[] Column = [1, null, Three];

    /// <summary>Distinct non-null entries of the column.</summary>
    private static readonly long[] Entries = [1, Three];

    /// <summary>Two flat values.</summary>
    private static readonly long[] Pair = [1, ExpectedCount];

    /// <summary>A code beyond the two entries.</summary>
    private static readonly int[] Beyond = [0, (int)ExpectedCount];

    /// <summary>A negative code.</summary>
    private static readonly int[] Negative = [-1, 0];

    /// <summary>A mask with no words.</summary>
    private static readonly ulong[] NoWords = [];

    /// <summary>A mask with only the first row valid.</summary>
    private static readonly ulong[] FirstValid = [1];

    /// <summary>The OPTIMIZER-07 query and its row engine answer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SqlReference()
    {
        var rows = await new Database().Current.QuerySql("SELECT SUM(x),COUNT(x) FROM (VALUES (1),(NULL),(3)) t(x)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        object?[] values = [.. rows[0].Values];
        await Assert.That(Convert.ToInt64(values[0], CultureInfo.InvariantCulture)).IsEqualTo(ExpectedSum);
        await Assert.That(Convert.ToInt64(values[1], CultureInfo.InvariantCulture)).IsEqualTo(ExpectedCount);
    }

    /// <summary>Every capacity, encoding and path yields (4, 2), and repeated selections count repeated rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Transparent()
    {
        int[] capacities = [1, Repeat, 2048];
        VectorEncoding[] encodings = [VectorEncoding.Flat, VectorEncoding.Constant, VectorEncoding.Dictionary];
        foreach (var capacity in capacities)
        {
            foreach (var encoding in encodings)
            {
                await CheckAsync(capacity, encoding, VectorExecution.Scalar);
                await CheckAsync(capacity, encoding, VectorExecution.Vector);
            }
        }
    }

    /// <summary>Validates encodings at construction.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInvalidColumns()
    {
        const int Overfull = VectorFixture.Bits + 1;
        await Assert.That(static () => VectorColumns.Flat<long>(new long[Overfull], FirstValid)).Throws<ArgumentException>();
        await Assert.That(static () => VectorColumns.Dictionary<long>(Pair, Beyond, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => VectorColumns.Dictionary<long>(Pair, Negative, null)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => VectorColumns.Dictionary<long>(Pair, Beyond, NoWords)).Throws<ArgumentException>();
        await Assert.That(VectorColumns.Dictionary<long>(Pair, Beyond, FirstValid).Length).IsEqualTo(Beyond.Length);
        await Assert.That(static () => VectorColumns.Constant(1L, false, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => VectorColumns.Sequence(0, 1, -1)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => VectorColumns.Sequence(long.MaxValue, 1, Repeat)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => VectorColumns.Sequence(long.MinValue, -1, Repeat)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(VectorColumns.Sequence(long.MaxValue, long.MaxValue, 1).Length).IsEqualTo(1);
        await Assert.That(static () => new VectorBatch<long>(VectorColumns.Flat<long>(Pair, null), Negative.AsMemory(0, 1))).Throws<ArgumentOutOfRangeException>();
        await Assert.That(static () => new VectorBatch<long>(VectorColumns.Flat<long>(Pair, null), Beyond.AsMemory(1))).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Reads each encoding through the shared logical interface.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LogicalReads()
    {
        const long Start = -4;
        const long Step = 3;
        const int Length = 4;
        const long Last = 5;
        int[] codes = [1, -1, 0];
        int[] selection = [Repeat, 0, 0];
        ulong[] mask = [0b101];
        var dictionary = new VectorBatch<long>(VectorColumns.Dictionary<long>(Entries, codes, mask), selection);
        await Assert.That(dictionary.Count).IsEqualTo(selection.Length);
        await Assert.That(dictionary.TryRead(0, out var first) && first == 1).IsTrue();
        await Assert.That(dictionary.TryRead(1, out var second) && second == Three).IsTrue();
        var nullConstant = new VectorBatch<long>(VectorColumns.Constant(Three, true, Repeat), null);
        await Assert.That(nullConstant.TryRead(1, out _)).IsFalse();
        var sequence = new VectorBatch<long>(VectorColumns.Sequence(Start, Step, Length), null);
        await Assert.That(sequence.TryRead(Length - 1, out var last) && last == Last).IsTrue();
        await Assert.That(default(VectorBatch<long>).Count).IsEqualTo(0);
    }

    /// <summary>Checks one capacity, encoding and path.</summary>
    /// <param name="capacity">Maximum rows per batch.</param>
    /// <param name="encoding">Input encoding.</param>
    /// <param name="mode">Implementation.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(int capacity, VectorEncoding encoding, VectorExecution mode)
    {
        var integers = Batches(capacity, encoding, 1);
        var result = await integers.ToAsyncEnumerable().AggregateAsync(mode, CancellationToken.None);
        await Assert.That(result.Sum).IsEqualTo(ExpectedSum);
        await Assert.That(result.Count).IsEqualTo(ExpectedCount);
        var repeated = await Batches(capacity, encoding, Repeat).ToAsyncEnumerable().AggregateAsync(mode, CancellationToken.None);
        await Assert.That(repeated.Sum).IsEqualTo(ExpectedSum * Repeat);
        await Assert.That(repeated.Count).IsEqualTo(ExpectedCount * Repeat);
        var doubles = new VectorBatch<double>[integers.Length];
        for (var index = 0; index < doubles.Length; index++)
        {
            doubles[index] = ToDouble(integers[index]);
        }

        var real = await doubles.ToAsyncEnumerable().AggregateAsync(mode, CancellationToken.None);
        await Assert.That(real.Sum).IsEqualTo(ExpectedSum);
        await Assert.That(real.Count).IsEqualTo(ExpectedCount);
        var filtered = await integers.ToAsyncEnumerable().Where(VectorComparison.GreaterOrEqual, 1, mode, CancellationToken.None)
            .AggregateAsync(mode, CancellationToken.None);
        await Assert.That(filtered).IsEqualTo(result);
        var kept = await doubles.ToAsyncEnumerable().Where(VectorComparison.Less, Three, mode, CancellationToken.None).AggregateAsync(mode, CancellationToken.None);
        await Assert.That(kept.Sum).IsEqualTo(1);
        await Assert.That(kept.Count).IsEqualTo(1);
    }

    /// <summary>Encodes the OPTIMIZER-07 column into batches of a capacity.</summary>
    /// <param name="capacity">Maximum physical rows per batch.</param>
    /// <param name="encoding">Encoding.</param>
    /// <param name="repeat">Times each logical row is selected; one means no selection.</param>
    /// <returns>Batches.</returns>
    private static VectorBatch<long>[] Batches(int capacity, VectorEncoding encoding, int repeat)
    {
        var batches = new List<VectorBatch<long>>();
        for (var start = 0; start < Column.Length; start += capacity)
        {
            var length = Math.Min(capacity, Column.Length - start);
            if (encoding == VectorEncoding.Constant)
            {
                for (var row = start; row < start + length; row++)
                {
                    batches.Add(Select(VectorColumns.Constant(Column[row] ?? 0, Column[row] is null, 1), repeat));
                }

                continue;
            }

            var (flat, codes, mask) = Encode(start, length);
            var column = encoding == VectorEncoding.Flat ? VectorColumns.Flat<long>(flat, mask) : VectorColumns.Dictionary<long>(Entries, codes, mask);
            batches.Add(Select(column, repeat));
        }

        return [.. batches];
    }

    /// <summary>Encodes a slice of the column as flat values, dictionary codes and validity.</summary>
    /// <param name="start">First row.</param>
    /// <param name="length">Rows.</param>
    /// <returns>Values, codes and mask.</returns>
    private static (long[] Flat, int[] Codes, ulong[] Mask) Encode(int start, int length)
    {
        var mask = new ulong[(length + VectorFixture.Bits - 1) / VectorFixture.Bits];
        var flat = new long[length];
        var codes = new int[length];
        for (var row = 0; row < length; row++)
        {
            var value = Column[start + row];
            flat[row] = value ?? 0;
            codes[row] = value == Three ? 1 : 0;
            mask[row / VectorFixture.Bits] |= value is null ? 0 : 1UL << (row % VectorFixture.Bits);
        }

        return (flat, codes, mask);
    }

    /// <summary>Selects each physical row a number of times, or leaves the column unselected.</summary>
    /// <param name="column">Column.</param>
    /// <param name="repeat">Repeats per row.</param>
    /// <returns>Batch.</returns>
    private static VectorBatch<long> Select(in VectorColumn<long> column, int repeat)
    {
        if (repeat == 1)
        {
            return new(column, null);
        }

        var selection = new int[column.Length * repeat];
        for (var lane = 0; lane < selection.Length; lane++)
        {
            selection[lane] = lane / repeat;
        }

        return new(column, selection);
    }

    /// <summary>Converts an integer batch into the same double encoding.</summary>
    /// <param name="batch">Integer batch.</param>
    /// <returns>Double batch.</returns>
    private static VectorBatch<double> ToDouble(in VectorBatch<long> batch)
    {
        var column = batch.Column;
        if (column.Encoding == VectorEncoding.Constant)
        {
            return new(VectorColumns.Constant((double)column.Start, column.NullConstant, column.Length), batch.Selection);
        }

        var source = column.Values.Span;
        var values = new double[source.Length];
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = source[index];
        }

        var converted = column.Encoding == VectorEncoding.Dictionary
            ? VectorColumns.Dictionary<double>(values, column.Codes, column.Validity)
            : VectorColumns.Flat<double>(values, column.Validity);
        return new(converted, batch.Selection);
    }
}
