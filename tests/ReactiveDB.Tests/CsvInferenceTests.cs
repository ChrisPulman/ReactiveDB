// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Inferred CSV query behavior.</summary>
public sealed class CsvInferenceTests
{
    /// <summary>Reader query.</summary>
    private const string Query = "SELECT * FROM read_csv_auto('input')";

    /// <summary>Infers scalar values and evaluates typed predicates.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task InfersScalars()
    {
        using var reader = new StringReader("id,amount,enabled,created,label\n1,2.5,true,2026-01-01,alpha\n2,3,false,2026-01-02,\n");
        var rows = await reader.QueryCsvAutoAsync("SELECT * FROM read_csv_auto('input') WHERE id > 1", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        const long expectedId = 2;
        const double expectedAmount = 3;
        await Assert.That(rows[0]["id"]).IsEqualTo(expectedId);
        await Assert.That(rows[0]["amount"]).IsEqualTo(expectedAmount);
        await Assert.That((bool)rows[0]["enabled"]!).IsFalse();
        await Assert.That(rows[0]["label"]).IsNull();
    }

    /// <summary>Generates names when input has no header.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task GeneratesNames()
    {
        using var reader = new StringReader("1;true\n2;false\n");
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        const int expected = 2;
        await Assert.That(rows.Length).IsEqualTo(expected);
        await Assert.That(rows[0]["column0"]).IsEqualTo(1L);
    }

    /// <summary>Preserves text fallback and empty inputs.</summary>
    /// <param name="text">Input.</param>
    /// <param name="expected">Row count.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("", 0)]
    [Arguments("id,time\n1,12:30:45\n", 1)]
    [Arguments("alpha,beta\ngamma,delta\n", 2)]
    [Arguments("id,value\n1,2\n2,text\n", 2)]
    [Arguments("id,flag\n1,\n2,\n", 2)]
    [Arguments("id,id\n1,2\n", 1)]
    [Arguments("id,\n1,2\n", 1)]
    public async Task Fallbacks(string text, int expected)
    {
        using var reader = new StringReader(text);
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expected);
    }

    /// <summary>Rejects invalid inputs and observes cancellation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Guards()
    {
        using var reader = new StringReader("1\n");
        await Assert.That(() => reader.QueryCsvAutoAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static () => CsvQueryExtensions.QueryCsvAutoAsync(null!, "x", CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await reader.QueryCsvAutoAsync(Query, cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Replays a sample ending inside a quoted record and rejects late schema drift.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task BoundedReplay()
    {
        const int padding = 70_000;
        using var reader = new StringReader($"id,name\n1,\"alpha\"\n2,\"{new string('x', padding)}\nend\"\n");
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        const int expected = 2;
        await Assert.That(rows.Length).IsEqualTo(expected);
        using var invalid = new StringReader($"id,name\n1,alpha\n2,\"{new string('x', padding)}\"\ntext,beta\n");
        await Assert.That(async () => await invalid.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Supports early disposal without closing the caller reader.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task EarlyDisposal()
    {
        using var reader = new StringReader("1\n2\n");
        using var queryCancellation = new CancellationTokenSource();
        using var enumerationCancellation = new CancellationTokenSource();
        await using (var iterator = reader.QueryCsvAutoAsync(Query, queryCancellation.Token).GetAsyncEnumerator(enumerationCancellation.Token))
        {
            await Assert.That(await iterator.MoveNextAsync()).IsTrue();
        }

        await Assert.That(reader.Read()).IsEqualTo(-1);
    }

    /// <summary>Resolves case-insensitive collisions in generated fallback names.</summary>
    /// <param name="header">Original names.</param>
    /// <param name="first">Retained first name.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("column1,column1", "column1")]
    [Arguments("COLUMN1,", "COLUMN1")]
    public async Task UniqueGeneratedNames(string header, string first)
    {
        using var reader = new StringReader($"{header}\r\n1,2\r\n");
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0][first]).IsEqualTo(1L);
        const long second = 2;
        await Assert.That(rows[0]["column1_"]).IsEqualTo(second);
    }

    /// <summary>Continues resolving collisions until the generated name is unique.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task RepeatedGeneratedCollision()
    {
        using var reader = new StringReader("column2,column2_,column2\r\n1,2,3\r\n");
        var rows = await reader.QueryCsvAutoAsync(Query, CancellationToken.None).ToArrayAsync();
        const long second = 2;
        const long third = 3;
        await Assert.That(rows[0]["column2"]).IsEqualTo(1L);
        await Assert.That(rows[0]["column2_"]).IsEqualTo(second);
        await Assert.That(rows[0]["column2__"]).IsEqualTo(third);
    }
}
