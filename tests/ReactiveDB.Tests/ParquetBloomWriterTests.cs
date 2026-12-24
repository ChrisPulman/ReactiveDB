// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks Parquet Bloom writer options and empty column chunks.</summary>
public sealed class ParquetBloomWriterTests
{
    /// <summary>One split-block filter size.</summary>
    private const int BlockBytes = 32;

    /// <summary>Largest accepted filter size.</summary>
    private const int MaximumBytes = 134_217_728;

    /// <summary>Rows in a complete group.</summary>
    private const int GroupSize = 2;

    /// <summary>Number of groups in the three-row fixture.</summary>
    private const int GroupCount = 2;

    /// <summary>Integer column name.</summary>
    private const string Number = "number";

    /// <summary>Boolean column name.</summary>
    private const string Flag = "flag";

    /// <summary>Optional integer and Boolean columns.</summary>
    private static readonly ParquetField[] Fields = [ParquetField.Scalar(Number, typeof(int)), ParquetField.Scalar(Flag, typeof(bool))];

    /// <summary>Unpopulated serialized split block.</summary>
    private static readonly byte[] EmptyBlock = new byte[BlockBytes];

    /// <summary>Rejects invalid filter sizes before publishing bytes.</summary>
    /// <param name="size">Invalid filter size in bytes.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(1)]
    [Arguments(BlockBytes - 1)]
    [Arguments(BlockBytes + 1)]
    [Arguments(MaximumBytes + BlockBytes)]
    public async Task RejectsInvalidFilterSize(int size)
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { BloomFilterBytes = size };
        await Assert.That(async () => await Parquet.WriteFieldsAsync(Rows().ToAsyncEnumerable(), Fields, output, options, CancellationToken.None))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0L);
    }

    /// <summary>Default and explicit zero do not emit filters.</summary>
    /// <param name="explicitZero">Whether zero is explicitly supplied.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DefaultAndZeroDisableFilters(bool explicitZero)
    {
        var options = explicitZero ? new ParquetWriteOptions { BloomFilterBytes = 0 } : new ParquetWriteOptions();
        await Assert.That(options.BloomFilterBytes).IsEqualTo(0);
        await using var output = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(Rows().ToAsyncEnumerable(), Fields, output, options, CancellationToken.None);
        var filters = await Parquet.ReadBloomFiltersAsync(output, [Number], CancellationToken.None);
        await Assert.That(filters.Count).IsEqualTo(1);
        await Assert.That(filters[0]).IsNull();
    }

    /// <summary>Each all-null integer group has an empty filter while Boolean groups omit filters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullOnlyAndBooleanColumnsAcrossGroups()
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { BloomFilterBytes = BlockBytes, RowGroupSize = GroupSize };
        _ = await Parquet.WriteFieldsAsync(Rows().ToAsyncEnumerable(), Fields, output, options, CancellationToken.None);
        var numbers = await Parquet.ReadBloomFiltersAsync(output, [Number], CancellationToken.None);
        var flags = await Parquet.ReadBloomFiltersAsync(output, [Flag], CancellationToken.None);
        await Assert.That(numbers.Count).IsEqualTo(GroupCount);
        await Assert.That(flags.Count).IsEqualTo(GroupCount);
        foreach (var filter in numbers)
        {
            await Assert.That(filter).IsNotNull();
            await Assert.That(filter!.ToBytes()).IsEquivalentTo(EmptyBlock);
            await Assert.That(filter.MightContain(Convert.FromHexString("01000000"))).IsFalse();
        }

        foreach (var filter in flags)
        {
            await Assert.That(filter).IsNull();
        }
    }

    /// <summary>An empty file has no row groups or column Bloom filters.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EmptyInputHasNoFilters()
    {
        await using var output = new MemoryStream();
        var options = new ParquetWriteOptions { BloomFilterBytes = BlockBytes, RowGroupSize = GroupSize };
        _ = await Parquet.WriteFieldsAsync(AsyncEnumerable.Empty<IReadOnlyDictionary<string, object?>>(), Fields, output, options, CancellationToken.None);
        var numbers = await Parquet.ReadBloomFiltersAsync(output, [Number], CancellationToken.None);
        var flags = await Parquet.ReadBloomFiltersAsync(output, [Flag], CancellationToken.None);
        await Assert.That(numbers.Count).IsEqualTo(0);
        await Assert.That(flags.Count).IsEqualTo(0);
    }

    /// <summary>Creates three rows with a null integer and varying Boolean values.</summary>
    /// <returns>The input rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IReadOnlyDictionary<string, object?>[] Rows() =>
    [
        new Dictionary<string, object?> { [Number] = null, [Flag] = true },
        new Dictionary<string, object?> { [Number] = null, [Flag] = false },
        new Dictionary<string, object?> { [Number] = null, [Flag] = null },
    ];
}
