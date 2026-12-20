// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Field-ID budgets count each selected physical value once regardless of output aliases.</summary>
public sealed class ParquetProjectionLimitTests
{
    /// <summary>Stored name of the projected field.</summary>
    private const string Reading = "reading";

    /// <summary>Unselected large payload.</summary>
    private const string Payload = "payload";

    /// <summary>Stored identifier of the numeric leaf.</summary>
    private const int LeafId = 11;

    /// <summary>Decoded page allowance smaller than the skipped payload.</summary>
    private const int PageBudget = 256;

    /// <summary>Two aliases of a single scalar fit the budget for one value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChargesDuplicateFlatAliasesOnce()
    {
        ParquetField[] fields = [ParquetField.Scalar(Reading, typeof(int)).WithFieldId(LeafId), ParquetField.Scalar(Payload, typeof(string))];
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Reading] = 1, [Payload] = new string('x', PageBudget) }];
        await using var source = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, ParquetCompression.Gzip, true, false, default);
        await using var guarded = await ParquetDeniedChunkStream.CreateAsync(source, Payload);
        var limits = new ParquetReadLimits(guarded.Length, 1, 1, PageBudget);
        var projection = new Dictionary<string, int> { ["first"] = LeafId, ["second"] = LeafId };
        var row = await Parquet.ReadByFieldIdAsync(guarded, projection, limits, default).SingleAsync();
        await Assert.That(ParquetValueText.Render(row)).IsEqualTo("{first:1,second:1}");
        await Assert.That(async () => await Parquet.ReadAsync(source, limits, default).SingleAsync()).Throws<InvalidDataException>();
    }

    /// <summary>Overlapping list and element selectors share physical values including a null element.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChargesListAndChildOnce()
    {
        const int listId = 12;
        const int values = 2;
        var element = ParquetField.Scalar("element", typeof(int)).WithFieldId(LeafId);
        ParquetField[] fields = [ParquetField.List(Reading, element).WithFieldId(listId), ParquetField.Scalar(Payload, typeof(string))];
        IReadOnlyDictionary<string, object?>[] rows = [new Dictionary<string, object?> { [Reading] = new object?[] { 1, null }, [Payload] = new string('x', PageBudget) }];
        await using var source = new MemoryStream();
        _ = await Parquet.WriteFieldsAsync(rows.ToAsyncEnumerable(), fields, source, ParquetCompression.Gzip, true, false, default);
        await using var guarded = await ParquetDeniedChunkStream.CreateAsync(source, Payload);
        var limits = new ParquetReadLimits(guarded.Length, 1, values, PageBudget);
        var projection = new Dictionary<string, int> { ["whole"] = listId, ["child"] = LeafId };
        var row = await Parquet.ReadByFieldIdAsync(guarded, projection, limits, default).SingleAsync();
        await Assert.That(ParquetValueText.Render(row)).IsEqualTo("{whole:[1,null],child:[1,null]}");
        var shortLimit = new ParquetReadLimits(guarded.Length, 1, values - 1, PageBudget);
        await Assert.That(async () => await Parquet.ReadByFieldIdAsync(guarded, projection, shortLimit, default).SingleAsync()).Throws<InvalidDataException>();
    }
}
