// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Deterministic two-table order dataset and its independently computed reference results.</summary>
/// <remarks>Every value derives from <see cref="Seed"/> and the order count, so the same arguments reproduce identical rows on every runtime.</remarks>
internal sealed class EndToEndDataset
{
    /// <summary>Generator seed recorded with every result.</summary>
    public const ulong Seed = 0x5EED_0337UL;

    /// <summary>Orders per customer.</summary>
    public const int OrdersPerCustomer = 8;

    /// <summary>Point probes per read operation, half present and half missing.</summary>
    public const int ProbeCount = 64;

    /// <summary>Rows appended, updated and deleted by one write cycle.</summary>
    public const int WriteBatch = 256;

    /// <summary>Journal commits retained after the checkpoint for recovery.</summary>
    public const int JournalCommits = 16;

    /// <summary>Order statuses.</summary>
    public const int StatusCount = 4;

    /// <summary>Customer regions.</summary>
    public const int RegionCount = 16;

    /// <summary>Rows per generated INSERT statement.</summary>
    public const int InsertChunk = 1024;

    /// <summary>Largest generated amount.</summary>
    public const int MaximumAmount = 10_000;

    /// <summary>Distinct note strings.</summary>
    public const int NoteVariants = 64;

    /// <summary>One in this many orders references a missing customer.</summary>
    public const int OrphanDivisor = 32;

    /// <summary>Selector threshold out of <see cref="OrphanDivisor"/> below which an order uses a hot customer.</summary>
    public const int HotThreshold = 24;

    /// <summary>Hot customers are this fraction of all customers.</summary>
    public const int HotDivisor = 8;

    /// <summary>One in this many notes is null.</summary>
    public const int NullNoteDivisor = 4;

    /// <summary>Selective range covers this fraction of orders.</summary>
    public const int RangeDivisor = 16;

    /// <summary>Probe positions cycle through present, above-range, present and below-range keys.</summary>
    public const int ProbePattern = 2;

    /// <summary>Amount added to each appended row by the write cycle.</summary>
    public const int UpdateIncrement = 1;

    /// <summary>Recorded schema.</summary>
    internal static readonly ImmutableArray<string> Schema =
    [
        "CREATE TABLE customers (id BIGINT PRIMARY KEY, region BIGINT, tier BIGINT)",
        "CREATE TABLE orders (id BIGINT PRIMARY KEY, customer_id BIGINT, amount BIGINT, status BIGINT, note TEXT)",
    ];

    /// <summary>Initializes a new instance of the <see cref="EndToEndDataset"/> class.</summary>
    /// <param name="orders">Order count; a positive multiple of 1,024.</param>
    /// <exception cref="ArgumentOutOfRangeException">The order count is not a positive multiple of 1,024.</exception>
    public EndToEndDataset(int orders)
    {
        if (orders < InsertChunk || orders % InsertChunk != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(orders), orders, "Use a positive multiple of 1024 orders.");
        }

        Orders = orders;
        Customers = orders / OrdersPerCustomer;
        var random = new SplitMix64(Seed ^ (ulong)orders);
        Region = new long[Customers];
        Tier = new long[Customers];
        for (var id = 0; id < Customers; id++)
        {
            Region[id] = random.Next(RegionCount);
            Tier[id] = random.Next(StatusCount);
        }

        CustomerId = new long[orders];
        Amount = new long[orders];
        Status = new long[orders];
        Note = new string?[orders];
        GenerateOrders(random);
        InsertionOrder = Shuffle(random, orders);
        Probes = new long[ProbeCount];
        for (var index = 0; index < ProbeCount; index++)
        {
            Probes[index] = Probe(random, index, orders);
        }

        RangeLow = orders / NullNoteDivisor;
        RangeHigh = RangeLow + (orders / RangeDivisor) - 1;
    }

    /// <summary>Gets the order count.</summary>
    internal int Orders { get; }

    /// <summary>Gets the customer count.</summary>
    internal int Customers { get; }

    /// <summary>Gets customer regions by customer key.</summary>
    internal long[] Region { get; }

    /// <summary>Gets customer tiers by customer key.</summary>
    internal long[] Tier { get; }

    /// <summary>Gets order customer references by order key; some exceed the customer range.</summary>
    internal long[] CustomerId { get; }

    /// <summary>Gets order amounts by order key.</summary>
    internal long[] Amount { get; }

    /// <summary>Gets order statuses by order key.</summary>
    internal long[] Status { get; }

    /// <summary>Gets nullable duplicated notes by order key.</summary>
    internal string?[] Note { get; }

    /// <summary>Gets the shuffled order key insertion sequence.</summary>
    internal int[] InsertionOrder { get; }

    /// <summary>Gets probe keys; even positions exist and odd positions are missing.</summary>
    internal long[] Probes { get; }

    /// <summary>Gets the inclusive lower key of the selective range.</summary>
    internal long RangeLow { get; }

    /// <summary>Gets the inclusive upper key of the selective range.</summary>
    internal long RangeHigh { get; }

    /// <summary>Combines a key and value into an order-independent row contribution.</summary>
    /// <param name="key">Row key.</param>
    /// <param name="value">Row value.</param>
    /// <returns>Mixed contribution summed by checksums.</returns>
    internal static long Mix(long key, long value)
    {
        unchecked
        {
            return (long)SplitMix64.Finalize(((ulong)key * SplitMix64.Increment) ^ (ulong)value);
        }
    }

    /// <summary>Converts a SQL numeric result to a 64-bit integer.</summary>
    /// <param name="value">Result value.</param>
    /// <returns>Exact integer.</returns>
    /// <exception cref="InvalidDataException">The value is null or not numeric.</exception>
    internal static long ToInt64(object? value) => value switch
    {
        long number => number,
        int number => number,
        Int128 number => checked((long)number),
        decimal number => decimal.ToInt64(number),
        IConvertible number => number.ToInt64(CultureInfo.InvariantCulture),
        null => throw new InvalidDataException("Expected an integer result but found NULL."),
        _ => throw new InvalidDataException($"Expected an integer result but found {value.GetType()}."),
    };

    /// <summary>Throws when a measured result differs from the reference.</summary>
    /// <param name="workload">Workload name.</param>
    /// <param name="expected">Reference result.</param>
    /// <param name="actual">Measured result.</param>
    /// <exception cref="InvalidDataException">The results differ.</exception>
    internal static void Verify(string workload, ResultDigest expected, ResultDigest actual)
    {
        if (expected != actual)
        {
            throw new InvalidDataException($"{workload} returned {actual}; the reference evaluator expected {expected}.");
        }
    }

    /// <summary>Folds one grouped status row.</summary>
    /// <param name="status">Group key.</param>
    /// <param name="count">Row count.</param>
    /// <param name="notes">Non-null notes.</param>
    /// <param name="total">Amount sum.</param>
    /// <param name="low">Smallest amount.</param>
    /// <param name="high">Largest amount.</param>
    /// <returns>Row contribution.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long StatusRow(long status, long count, long notes, long total, long low, long high) =>
        Mix(Mix(Mix(status, count), Mix(notes, total)), Mix(low, high));

    /// <summary>Folds one grouped region row.</summary>
    /// <param name="region">Group key.</param>
    /// <param name="count">Matched orders.</param>
    /// <param name="total">Amount sum.</param>
    /// <returns>Row contribution.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static long RegionRow(long region, long count, long total) => Mix(region, Mix(count, total));

    /// <summary>Builds batched INSERT statements in shuffled key order.</summary>
    /// <returns>Customer statements followed by order statements.</returns>
    internal IReadOnlyList<string> InsertStatements()
    {
        var statements = new List<string>();
        var builder = new StringBuilder();
        for (var start = 0; start < Customers; start += InsertChunk)
        {
            _ = builder.Clear().Append("INSERT INTO customers VALUES ");
            var end = Math.Min(Customers, start + InsertChunk);
            for (var id = start; id < end; id++)
            {
                _ = builder.Append(CultureInfo.InvariantCulture, $"{(id == start ? string.Empty : ", ")}({id}, {Region[id]}, {Tier[id]})");
            }

            statements.Add(builder.ToString());
        }

        for (var start = 0; start < Orders; start += InsertChunk)
        {
            _ = builder.Clear().Append("INSERT INTO orders VALUES ");
            for (var index = start; index < start + InsertChunk; index++)
            {
                var id = InsertionOrder[index];
                AppendOrder(builder, index == start, id, CustomerId[id], Amount[id], Status[id], Note[id]);
            }

            statements.Add(builder.ToString());
        }

        return statements;
    }

    /// <summary>Builds the appended batch used by write cycles.</summary>
    /// <returns>One INSERT statement for keys following the dataset.</returns>
    internal string WriteBatchInsert()
    {
        var builder = new StringBuilder("INSERT INTO orders VALUES ");
        for (var offset = 0; offset < WriteBatch; offset++)
        {
            var id = Orders + offset;
            AppendOrder(builder, offset == 0, id, id % Customers, offset + 1, offset % StatusCount, null);
        }

        return builder.ToString();
    }

    /// <summary>Computes the appended batch after the write cycle increments each amount.</summary>
    /// <returns>Expected digest of the updated batch.</returns>
    internal ResultDigest ExpectedWriteBatch()
    {
        var digest = default(ResultDigest);
        for (var offset = 0; offset < WriteBatch; offset++)
        {
            digest = digest.Add(Mix(Orders + offset, offset + 1 + UpdateIncrement));
        }

        return digest;
    }

    /// <summary>Builds journal-tail updates that add one to every order amount across several commits.</summary>
    /// <returns>Non-overlapping UPDATE statements.</returns>
    internal IReadOnlyList<string> JournalUpdates()
    {
        var updates = new string[JournalCommits];
        var width = Orders / JournalCommits;
        for (var commit = 0; commit < JournalCommits; commit++)
        {
            updates[commit] = string.Create(CultureInfo.InvariantCulture, $"UPDATE orders SET amount = amount + 1 WHERE id BETWEEN {commit * width} AND {((commit + 1) * width) - 1}");
        }

        return updates;
    }

    /// <summary>Computes matched probe keys and amounts.</summary>
    /// <returns>Expected point-read digest.</returns>
    internal ResultDigest ExpectedPointReads()
    {
        var digest = default(ResultDigest);
        foreach (var key in Probes)
        {
            if (key >= 0 && key < Orders)
            {
                digest = digest.Add(Mix(key, Amount[key]));
            }
        }

        return digest;
    }

    /// <summary>Computes keys and amounts in the selective range.</summary>
    /// <returns>Expected range digest.</returns>
    internal ResultDigest ExpectedRange()
    {
        var digest = default(ResultDigest);
        for (var key = RangeLow; key <= RangeHigh; key++)
        {
            digest = digest.Add(Mix(key, Amount[key]));
        }

        return digest;
    }

    /// <summary>Computes every key and amount.</summary>
    /// <param name="increment">Amount added by the journal tail.</param>
    /// <returns>Expected full-scan digest.</returns>
    internal ResultDigest ExpectedScan(long increment)
    {
        var digest = default(ResultDigest);
        for (var key = 0; key < Orders; key++)
        {
            digest = digest.Add(Mix(key, Amount[key] + increment));
        }

        return digest;
    }

    /// <summary>Computes the inner or left join of orders to customer regions.</summary>
    /// <param name="outer">Retain orphan orders with a null region.</param>
    /// <returns>Expected join digest.</returns>
    internal ResultDigest ExpectedJoin(bool outer)
    {
        var digest = default(ResultDigest);
        for (var key = 0; key < Orders; key++)
        {
            var customer = CustomerId[key];
            if (customer < Customers)
            {
                digest = digest.Add(Mix(key, Region[customer]));
            }
            else if (outer)
            {
                digest = digest.Add(Mix(key, -1));
            }
        }

        return digest;
    }

    /// <summary>Computes per-status count, non-null notes, sum, minimum and maximum.</summary>
    /// <returns>Expected grouped digest in status order.</returns>
    internal ResultDigest ExpectedStatusAggregate()
    {
        var count = new long[StatusCount];
        var notes = new long[StatusCount];
        var total = new long[StatusCount];
        var low = new long[StatusCount];
        var high = new long[StatusCount];
        Array.Fill(low, long.MaxValue);
        for (var key = 0; key < Orders; key++)
        {
            var status = Status[key];
            count[status]++;
            notes[status] += Note[key] is null ? 0 : 1;
            total[status] += Amount[key];
            low[status] = Math.Min(low[status], Amount[key]);
            high[status] = Math.Max(high[status], Amount[key]);
        }

        var digest = default(ResultDigest);
        for (var status = 0; status < StatusCount; status++)
        {
            digest = digest.AddOrdered(status, StatusRow(status, count[status], notes[status], total[status], low[status], high[status]));
        }

        return digest;
    }

    /// <summary>Computes per-region count and amount for matched orders.</summary>
    /// <returns>Expected grouped join digest in region order.</returns>
    internal ResultDigest ExpectedRegionAggregate()
    {
        var count = new long[RegionCount];
        var total = new long[RegionCount];
        for (var key = 0; key < Orders; key++)
        {
            var customer = CustomerId[key];
            if (customer >= Customers)
            {
                continue;
            }

            count[Region[customer]]++;
            total[Region[customer]] += Amount[key];
        }

        var digest = default(ResultDigest);
        var position = 0;
        for (var region = 0; region < RegionCount; region++)
        {
            if (count[region] == 0)
            {
                continue;
            }

            digest = digest.AddOrdered(position, RegionRow(region, count[region], total[region]));
            position++;
        }

        return digest;
    }

    /// <summary>Appends one order tuple.</summary>
    /// <param name="builder">Statement text.</param>
    /// <param name="first">Omit the separator.</param>
    /// <param name="id">Order key.</param>
    /// <param name="customer">Customer reference.</param>
    /// <param name="amount">Amount.</param>
    /// <param name="status">Status.</param>
    /// <param name="note">Nullable note.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static void AppendOrder(StringBuilder builder, bool first, long id, long customer, long amount, long status, string? note) =>
        builder.Append(CultureInfo.InvariantCulture, $"{(first ? string.Empty : ", ")}({id}, {customer}, {amount}, {status}, {(note is null ? "NULL" : $"'{note}'")})");

    /// <summary>Returns an existing key at even positions and a missing key above or below the range otherwise.</summary>
    /// <param name="random">Generator.</param>
    /// <param name="index">Probe position.</param>
    /// <param name="orders">Order count.</param>
    /// <returns>Probe key.</returns>
    private static long Probe(SplitMix64 random, int index, int orders)
    {
        var key = random.Next(orders);
        if (index % ProbePattern == 0)
        {
            return key;
        }

        return index / ProbePattern % ProbePattern == 0 ? orders + key : -1 - key;
    }

    /// <summary>Creates a Fisher-Yates permutation of the order keys.</summary>
    /// <param name="random">Generator.</param>
    /// <param name="orders">Order count.</param>
    /// <returns>Insertion sequence.</returns>
    private static int[] Shuffle(SplitMix64 random, int orders)
    {
        var sequence = new int[orders];
        for (var index = 0; index < orders; index++)
        {
            sequence[index] = index;
        }

        for (var index = orders - 1; index > 0; index--)
        {
            var swap = (int)random.Next(index + 1);
            (sequence[index], sequence[swap]) = (sequence[swap], sequence[index]);
        }

        return sequence;
    }

    /// <summary>Generates skewed customer references, amounts, statuses and nullable duplicated notes.</summary>
    /// <param name="random">Generator.</param>
    private void GenerateOrders(SplitMix64 random)
    {
        var hot = Math.Max(1, Customers / HotDivisor);
        for (var id = 0; id < Orders; id++)
        {
            var selector = random.Next(OrphanDivisor);
            CustomerId[id] = selector switch
            {
                0 => Customers + random.Next(Customers),
                < HotThreshold => random.Next(hot),
                _ => random.Next(Customers),
            };
            Amount[id] = 1 + random.Next(MaximumAmount);
            Status[id] = random.Next(StatusCount);
            Note[id] = random.Next(NullNoteDivisor) == 0 ? null : string.Create(CultureInfo.InvariantCulture, $"note-{random.Next(NoteVariants)}");
        }
    }
}
