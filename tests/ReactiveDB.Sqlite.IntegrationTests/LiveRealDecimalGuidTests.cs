// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact decimal and GUID provider parameters and typed projections.</summary>
public sealed class LiveRealDecimalGuidTests
{
    /// <summary>Round trips parameter values and matches them without SQL literal formatting.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DecimalAndGuidParametersRoundTripAndMatch()
    {
        await using var anchor = await LiveRealFixture.OpenAsync();
        var database = LiveRealFixture.Database(anchor);
        await LiveRealFixture.ExecuteAsync(anchor, static command => command.CommandText = "CREATE TABLE values_table(amount TEXT, identifier TEXT)");
        const decimal amount = 12345678901234567890.12345678M;
        var identifier = Guid.Parse("12345678-1234-5678-9abc-def012345678");
        var parameters = new Dictionary<string, object?> { ["@amount"] = amount, ["@identifier"] = identifier };
        var affected = await database.ExecuteAsync(
            static command => command.CommandText = "INSERT INTO values_table(amount,identifier) VALUES (@amount,@identifier)",
            parameters,
            CancellationToken.None);
        await Assert.That(affected).IsEqualTo(1);
        var row = await database.QueryAsync(
            static command => command.CommandText = "SELECT amount, identifier FROM values_table WHERE amount = @amount AND identifier = @identifier",
            parameters,
            static record => (Amount: record.GetDecimal(0), Identifier: record.GetGuid(1)),
            CancellationToken.None).SingleAsync();
        await Assert.That(row.Amount).IsEqualTo(amount);
        await Assert.That(row.Identifier).IsEqualTo(identifier);
        var unmatched = new Dictionary<string, object?> { ["@amount"] = amount + 1, ["@identifier"] = identifier };
        var missing = await database.QueryAsync(
            static command => command.CommandText = "SELECT amount FROM values_table WHERE amount = @amount AND identifier = @identifier",
            unmatched,
            static record => record.GetDecimal(0),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(missing.Length).IsEqualTo(0);
    }
}
