// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>CSV padding participates in bounded schema inference.</summary>
public sealed class CsvPaddingInferenceTests
{
    /// <summary>Optional trailing column.</summary>
    private const string Label = "label";

    /// <summary>Accepted row count.</summary>
    private const int ExpectedRows = 2;

    /// <summary>Last accepted identifier.</summary>
    private const long LastId = 2;

    /// <summary>Present cells in short sample records determine their column types.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ShortSampleRecordsInferPresentColumns()
    {
        using var reader = new StringReader("id,enabled,label\n1,true\n2,false\n");
        var rows = await reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input', header=true, null_padding=true)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That((bool)rows[0]["enabled"]!).IsTrue();
        await Assert.That(rows[0][Label]).IsNull();
        await Assert.That(rows[1]["id"]).IsEqualTo(LastId);
        await Assert.That((bool)rows[1]["enabled"]!).IsFalse();
        await Assert.That(rows[1][Label]).IsNull();
    }

    /// <summary>A short numeric second record identifies the preceding text header.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ShortSecondRecordDetectsHeader()
    {
        using var reader = new StringReader("id,label\n1\n2\n");
        var rows = await reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input', null_padding=true)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0][Label]).IsNull();
        await Assert.That(rows[1]["id"]).IsEqualTo(LastId);
    }

    /// <summary>Ignored overwide records cannot widen inferred numeric columns to text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OverwideRecordsDoNotAffectInference()
    {
        using var reader = new StringReader("id,label\ntext,ignored,extra\n1\n2\n");
        var rows = await reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input', header=true, null_padding=true, ignore_errors=true)", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(ExpectedRows);
        await Assert.That(rows[0]["id"]).IsEqualTo(1L);
        await Assert.That(rows[0][Label]).IsNull();
        await Assert.That(rows[1]["id"]).IsEqualTo(LastId);
    }
}
