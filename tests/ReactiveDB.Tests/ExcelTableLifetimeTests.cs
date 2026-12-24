// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks structured table argument validation, cancellation and caller stream ownership.</summary>
public sealed class ExcelTableLifetimeTests
{
    /// <summary>The fixture table name.</summary>
    private const string TableName = "Sensors";

    /// <summary>The number of data rows excluding headers and totals.</summary>
    private const int RowCount = 2;

    /// <summary>Discovery rejects null workbook streams.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullDiscoveryStream() =>
        await Assert.That(static async () => await ExcelWorkbook.ReadTablesAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();

    /// <summary>Table readers validate null inputs before enumeration begins.</summary>
    /// <param name="typed">Whether to select the typed table reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task NullReaderInputs(bool typed)
    {
        await Assert.That(() =>
        {
            _ = Select(null!, TableName, typed, CancellationToken.None);
        }).Throws<ArgumentNullException>();
        await using var stream = ExcelTableFixture.Create();
        await Assert.That(() =>
        {
            _ = Select(stream, null!, typed, CancellationToken.None);
        }).Throws<ArgumentNullException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Blank table names fail immediately without requiring an enumerator.</summary>
    /// <param name="typed">Whether to select the typed table reader.</param>
    /// <param name="name">Invalid table name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "")]
    [Arguments(true, "")]
    [Arguments(false, " ")]
    [Arguments(true, " ")]
    [Arguments(false, "\t\r\n")]
    [Arguments(true, "\t\r\n")]
    public async Task BlankNames(bool typed, string name)
    {
        await using var stream = ExcelTableFixture.Create();
        await Assert.That(() =>
        {
            _ = Select(stream, name, typed, CancellationToken.None);
        }).Throws<ArgumentException>();
        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Pre-canceled table discovery preserves the stream for subsequent successful discovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DiscoveryCancellation()
    {
        await using var stream = ExcelTableFixture.Create();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await ExcelWorkbook.ReadTablesAsync(stream, cancellation.Token)).Throws<OperationCanceledException>();
        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var tables = await ExcelWorkbook.ReadTablesAsync(stream, CancellationToken.None);
        await Assert.That(tables.Count).IsEqualTo(1);
        await Assert.That(tables[0].Name).IsEqualTo(TableName);
    }

    /// <summary>Either cancellation token stops the first table iterator move while preserving the source.</summary>
    /// <param name="typed">Whether to select the typed table reader.</param>
    /// <param name="consumer">Whether cancellation comes from WithCancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task PreCanceledIterator(bool typed, bool consumer)
    {
        await using var stream = ExcelTableFixture.Create();
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var rows = Select(stream, TableName, typed, query.Token);
        await (consumer ? enumeration : query).CancelAsync();
        await using (var cursor = rows.WithCancellation(enumeration.Token).GetAsyncEnumerator())
        {
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
    }

    /// <summary>Cancellation between data rows interrupts the next move even when worksheet data was buffered.</summary>
    /// <param name="typed">Whether to select the typed table reader.</param>
    /// <param name="consumer">Whether cancellation comes from WithCancellation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CancellationBetweenDataRows(bool typed, bool consumer)
    {
        await using var stream = ExcelTableFixture.Create();
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        await using (var cursor = Select(stream, TableName, typed, query.Token).WithCancellation(enumeration.Token).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(1M);
            await (consumer ? enumeration : query).CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var rows = await Select(stream, TableName, typed, CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[1][0]).IsEqualTo((decimal)RowCount);
    }

    /// <summary>Disposing a partial table read releases resources and leaves the source reusable.</summary>
    /// <param name="typed">Whether to select the typed table reader.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyDisposal(bool typed)
    {
        await using var stream = ExcelTableFixture.Create();
        await using (var cursor = Select(stream, TableName, typed, CancellationToken.None).GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[0]).IsEqualTo(1M);
        }

        await Assert.That(stream.CanRead).IsTrue();
        stream.Position = 0;
        var rows = await Select(stream, TableName, typed, CancellationToken.None).ToArrayAsync(CancellationToken.None);
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][0]).IsEqualTo(1M);
        await Assert.That(rows[1][0]).IsEqualTo((decimal)RowCount);
    }

    /// <summary>Selects the raw or typed table reader without enumerating it.</summary>
    /// <param name="stream">Caller-owned workbook stream.</param>
    /// <param name="name">Table display name.</param>
    /// <param name="typed">Whether to apply cell style conversion.</param>
    /// <param name="token">Query cancellation token.</param>
    /// <returns>The lazy table data rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static IAsyncEnumerable<object?[]> Select(Stream stream, string name, bool typed, CancellationToken token) => typed
        ? ExcelWorkbook.ReadTableTypedAsync(stream, name, token)
        : ExcelWorkbook.ReadTableAsync(stream, name, token);
}
