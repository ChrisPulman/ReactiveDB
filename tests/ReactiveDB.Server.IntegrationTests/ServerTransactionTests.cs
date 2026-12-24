// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks provider transactions publish successful changes and roll back application failures.</summary>
public sealed class ServerTransactionTests
{
    /// <summary>Read one owned row.</summary>
    private const string ReadSql = "SELECT reading FROM rx_writes WHERE id=@id";

    /// <summary>Owned successful transaction row.</summary>
    private const int CommittedId = 1_001;

    /// <summary>Owned rollback transaction row.</summary>
    private const int RolledBackId = 1_002;

    /// <summary>Initial measurement.</summary>
    private const int Initial = 10;

    /// <summary>Updated measurement.</summary>
    private const int Updated = 20;

    /// <summary>Identifier parameter.</summary>
    private const string IdParameter = "@id";

    /// <summary>Reading parameter.</summary>
    private const string ReadingParameter = "@reading";

    /// <summary>Reading result column.</summary>
    private const string ReadingColumn = "reading";

    /// <summary>Insert, read-your-write and update share the transaction and become visible after commit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SuccessfulTransactionReadsAndCommitsItsWrites()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        var parameters = Values(CommittedId, Initial);
        await database.TransactionAsync(
            async (session, token) =>
            {
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "INSERT INTO rx_writes(id,device,reading) VALUES(@id,'transaction',@reading)",
                    parameters,
                    token);
                var inserted = await session.QueryAsync(
                    static command => command.CommandText = ReadSql,
                    new Dictionary<string, object?> { [IdParameter] = CommittedId },
                    token).SingleAsync(token);
                await Assert.That(inserted[ReadingColumn]).IsEqualTo(Initial);
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "UPDATE rx_writes SET reading=@reading WHERE id=@id",
                    Values(CommittedId, Updated),
                    token);
                var updated = await session.QueryAsync(
                    static command => command.CommandText = ReadSql,
                    new Dictionary<string, object?> { [IdParameter] = CommittedId },
                    token).SingleAsync(token);
                await Assert.That(updated[ReadingColumn]).IsEqualTo(Updated);
            },
            CancellationToken.None);
        var committed = await database.QueryAsync(
            static command => command.CommandText = ReadSql,
            new Dictionary<string, object?> { [IdParameter] = CommittedId },
            CancellationToken.None).SingleAsync();
        await Assert.That(committed[ReadingColumn]).IsEqualTo(Updated);
    }

    /// <summary>An application exception after insert and update leaves no committed row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ApplicationFailureRollsBackAllWrites()
    {
        var fixture = await ServerFixture.OpenAsync();
        var database = fixture.Database;
        var failure = new InvalidOperationException("application failure");
        var thrown = await Assert.That(() => database.TransactionAsync(
            async (session, token) =>
            {
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "INSERT INTO rx_writes(id,device,reading) VALUES(@id,'rollback',@reading)",
                    Values(RolledBackId, Initial),
                    token);
                _ = await session.ExecuteAsync(
                    static command => command.CommandText = "UPDATE rx_writes SET reading=@reading WHERE id=@id",
                    Values(RolledBackId, Updated),
                    token);
                throw failure;
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(thrown).IsSameReferenceAs(failure);
        var row = await database.QueryAsync(
            static command => command.CommandText = "SELECT COUNT(*) AS n FROM rx_writes WHERE id=@id",
            new Dictionary<string, object?> { [IdParameter] = RolledBackId },
            CancellationToken.None).SingleAsync();
        await Assert.That(Convert.ToInt64(row["n"], CultureInfo.InvariantCulture)).IsEqualTo(0L);
    }

    /// <summary>Creates bound values restricted to this worker's row identifier.</summary>
    /// <param name="id">Owned row identifier.</param>
    /// <param name="reading">Measurement value.</param>
    /// <returns>Provider parameter values.</returns>
    private static Dictionary<string, object?> Values(int id, int reading) => new() { [IdParameter] = id, [ReadingParameter] = reading };
}
