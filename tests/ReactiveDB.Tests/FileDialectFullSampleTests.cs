// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks extended and complete sampling of rooted CSV files.</summary>
public sealed class FileDialectFullSampleTests
{
    /// <summary>Sample bound beyond the former default limit.</summary>
    private const int ExtendedSample = 300;

    /// <summary>Numeric records preceding the late type change.</summary>
    private const int PrefixRows = 270;

    /// <summary>Wide integer whose exact value cannot be represented by a double.</summary>
    private const string WideInteger = "9007199254740993";

    /// <summary>Inferred text field name.</summary>
    private const string Value = "value";

    /// <summary>Identifier of the final record.</summary>
    private const long FinalId = 2;

    /// <summary>Full or extended sampling finds late text and preserves mixed wide-number text across replay.</summary>
    /// <param name="sampleSize">SQL sampling limit, or minus one for all rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(ExtendedSample)]
    public async Task LateTextAndWideNumbersAreInferredAndReplayed(int sampleSize)
    {
        using var root = new TransferRoot();
        var prefix = string.Concat(Enumerable.Repeat($"1,7,{WideInteger},\n", PrefixRows - 1));
        await File.WriteAllTextAsync(root.Combine("sample.csv"), $"id,value,wide,missing\n1,,{WideInteger},\n{prefix}2,text,1.5,\n");
        var sql = $"SELECT id, value, wide, missing FROM read_csv_auto('sample.csv', header=true, sample_size={sampleSize})";
        var query = root.Database.QueryFilesSqlAsync(sql, CancellationToken.None);
        await AssertRowsAsync(await query.ToArrayAsync());
        await AssertRowsAsync(await query.ToArrayAsync());
    }

    /// <summary>Headerless input counts its first data record toward the requested sample.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeaderlessSampleIncludesFirstRecord()
    {
        using var root = new TransferRoot();
        var prefix = string.Concat(Enumerable.Repeat("1,2\n", ExtendedSample - 1));
        await File.WriteAllTextAsync(root.Combine("within.csv"), $"{prefix}1,text\n");
        await File.WriteAllTextAsync(root.Combine("after.csv"), $"{prefix}1,2\n1,text\n");
        const string within = "SELECT column0, column1 FROM read_csv_auto('within.csv', header=false, sample_size=300)";
        const string after = "SELECT column0, column1 FROM read_csv_auto('after.csv', header=false, sample_size=300)";
        var rows = await root.Database.QueryFilesSqlAsync(within, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExtendedSample);
        await Assert.That(rows[0]["column0"]).IsEqualTo(1L);
        await Assert.That(rows[0]["column1"]).IsEqualTo("2");
        await Assert.That(rows[^1]["column1"]).IsEqualTo("text");
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(after, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Width changes after the former bound are rejected for complete and extended samples.</summary>
    /// <param name="sampleSize">SQL sampling limit.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(ExtendedSample)]
    public async Task LateWidthMismatchFails(int sampleSize)
    {
        using var root = new TransferRoot();
        var prefix = string.Concat(Enumerable.Repeat("1,ok\n", ExtendedSample));
        await File.WriteAllTextAsync(root.Combine("bad.csv"), $"id,value\n{prefix}2,late,extra\n");
        var sql = $"SELECT * FROM read_csv_auto('bad.csv', header=true, sample_size={sampleSize})";
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Checks retained nulls, inferred text and exact original wide integer spelling.</summary>
    /// <param name="rows">One enumeration of the file query.</param>
    /// <returns>Test completion.</returns>
    private static async Task AssertRowsAsync(IReadOnlyDictionary<string, object?>[] rows)
    {
        await Assert.That(rows.Length).IsEqualTo(PrefixRows + 1);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0][Value]).IsNull();
        await Assert.That(rows[0]["wide"]).IsEqualTo(WideInteger);
        await Assert.That(rows[0]["missing"]).IsNull();
        await Assert.That(rows[1][Value]).IsEqualTo("7");
        await Assert.That(rows[^1]["id"]).IsEqualTo(FinalId);
        await Assert.That(rows[^1][Value]).IsEqualTo("text");
        await Assert.That(rows[^1]["wide"]).IsEqualTo("1.5");
        await Assert.That(rows[^1]["missing"]).IsNull();
    }
}
