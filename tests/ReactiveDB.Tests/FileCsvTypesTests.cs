// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks scalar inference and generated names for file-backed CSV.</summary>
public sealed class FileCsvTypesTests
{
    /// <summary>Length of the bounded inference prefix.</summary>
    private const int SampleRows = 256;

    /// <summary>Reads buffered and streaming records with distinct live cancellation tokens.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctLiveTokensAndTextFallback()
    {
        const string oversized = "+9223372036854775809";
        const string rowText = ",+9223372036854775809,+\n";
        const string varchar = "VARCHAR";
        var content = $"missing,oversized,sign\n{string.Concat(Enumerable.Repeat(rowText, SampleRows + 1))}";
        await using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        using var statement = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        var options = new SqlFileOptions(["input.csv"], null, false, false, true, false, ',');
        var data = await SqlFileCsv.ReadAsync(stream, options, statement.Token);
        var rows = await data.Rows.ToArrayAsync(consumer.Token);
        await Assert.That(rows.Length).IsEqualTo(SampleRows + 1);
        await Assert.That(data.Types[0]).IsEqualTo(varchar);
        await Assert.That(data.Types[1]).IsEqualTo(varchar);
        await Assert.That(data.Types[2]).IsEqualTo(varchar);
        await Assert.That(rows[^1][0]).IsNull();
        await Assert.That(rows[^1][1]).IsEqualTo(oversized);
        await Assert.That(rows[^1][2]).IsEqualTo("+");
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Infers boolean, mixed numeric, time, timestamp and text values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InfersScalarTypes()
    {
        using var root = new TransferRoot();
        const string content = "flag,number,reverse,clock,stamp,mixed\n"
            + "true,1,2.5,12:30:45.125,2026-01-02 03:04:05,7\n"
            + "false,1.5,3,01:02:03,2026-01-03T04:05:06,text\n";
        await File.WriteAllTextAsync(root.Combine("types.csv"), content);
        var rows = await root.Database.QueryFilesSqlAsync("SELECT * FROM read_csv_auto('types.csv', header=true)", CancellationToken.None).ToArrayAsync();
        const int count = 2;
        const double firstNumber = 1;
        const double secondNumber = 1.5;
        const double firstReverse = 2.5;
        const double secondReverse = 3;
        await Assert.That(rows.Length).IsEqualTo(count);
        await Assert.That((bool)rows[0]["flag"]!).IsTrue();
        await Assert.That((bool)rows[1]["flag"]!).IsFalse();
        await Assert.That(rows[0]["number"]).IsEqualTo(firstNumber);
        await Assert.That(rows[1]["number"]).IsEqualTo(secondNumber);
        await Assert.That(rows[0]["reverse"]).IsEqualTo(firstReverse);
        await Assert.That(rows[1]["reverse"]).IsEqualTo(secondReverse);
        await Assert.That(rows[0]["clock"]).IsEqualTo(TimeOnly.Parse("12:30:45.125", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(rows[1]["clock"]).IsEqualTo(TimeOnly.Parse("01:02:03", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(rows[0]["stamp"]).IsEqualTo(DateTime.Parse("2026-01-02 03:04:05", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(rows[1]["stamp"]).IsEqualTo(DateTime.Parse("2026-01-03 04:05:06", System.Globalization.CultureInfo.InvariantCulture));
        await Assert.That(rows[0]["mixed"]).IsEqualTo("7");
        await Assert.That(rows[1]["mixed"]).IsEqualTo("text");
    }

    /// <summary>Converts explicitly declared decimal values instead of inferring floating point.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DeclaredDecimal()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("decimal.csv"), "amount\n12.34\n");
        var rows = await root.Database.QueryFilesSqlAsync(
            "SELECT amount FROM read_csv('decimal.csv', header=true, columns={'amount':'DECIMAL(10,2)'})",
            CancellationToken.None).ToArrayAsync();
        const decimal expected = 12.34M;
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["amount"]).IsEqualTo(expected);
    }

    /// <summary>Resolves repeated fallback-name collisions case insensitively.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateHeaderNames()
    {
        using var root = new TransferRoot();
        await File.WriteAllTextAsync(root.Combine("names.csv"), "column2,column2_,COLUMN2\n1,2,3\n");
        var row = await root.Database.QueryFilesSqlAsync("SELECT * FROM read_csv('names.csv', header=true)", CancellationToken.None).SingleAsync();
        const long second = 2;
        const long third = 3;
        await Assert.That(row["column2"]).IsEqualTo(1L);
        await Assert.That(row["column2_"]).IsEqualTo(second);
        await Assert.That(row["column2__"]).IsEqualTo(third);
    }

    /// <summary>Rejects values after the sample that no longer match the inferred scalar type.</summary>
    /// <param name="sample">Value used throughout the inference prefix.</param>
    /// <param name="invalid">Late incompatible value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("true", "other")]
    [Arguments("1.5", "other")]
    [Arguments("12:30:45", "other")]
    [Arguments("2026-01-02 03:04:05", "other")]
    public async Task RejectsLateTypeDrift(string sample, string invalid)
    {
        using var root = new TransferRoot();
        var prefix = string.Concat(Enumerable.Repeat($"{sample}\n", SampleRows));
        await File.WriteAllTextAsync(root.Combine("late.csv"), $"value\n{prefix}{invalid}\n");
        await Assert.That(async () => await root.Database.QueryFilesSqlAsync("SELECT value FROM read_csv('late.csv', header=true)", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>();
    }
}
