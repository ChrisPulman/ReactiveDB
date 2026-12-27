// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;

namespace ReactiveDB.UI.Tests.Data.Links;

/// <summary>Checks metadata and scalar restoration in pushed desktop results.</summary>
public sealed class LinkSnapshotTests
{
    /// <summary>Name of the numeric column.</summary>
    private const string PriceColumn = "price";

    /// <summary>Wire value before decimal type restoration.</summary>
    private const long WholePrice = 2;

    /// <summary>Expected restored decimal value.</summary>
    private const decimal DecimalPrice = 2M;

    /// <summary>Year in the test date.</summary>
    private const int Year = 2026;

    /// <summary>Month in the test date.</summary>
    private const int Month = 12;

    /// <summary>Day in the test date.</summary>
    private const int Day = 26;

    /// <summary>Expected restored date value.</summary>
    private static readonly DateOnly ExpectedDay = new(Year, Month, Day);

    /// <summary>An empty snapshot retains the names supplied by the registered query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsColumnsOfEmptySnapshot()
    {
        await using var channel = new LinkSnapshotChannel(new(1, []), [new("id", "INTEGER"), new(PriceColumn, "DECIMAL")]);
        await Assert.That(channel.InTransaction).IsFalse();
        await foreach (var statement in channel.ExecuteAsync("items.list", ExecutionOptions.Everything, CancellationToken.None))
        {
            var count = 0;
            await foreach (var row in statement.Rows!.Rows)
            {
                count++;
            }

            await Assert.That(count).IsEqualTo(0);
            await Assert.That(string.Join(',', statement.Rows!.Columns.Current)).IsEqualTo("id,price");
        }
    }

    /// <summary>Live values use the declared SQL types and column order of ordinary link results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoresDeclaredTypesAndColumnOrder()
    {
        var row = ImmutableDictionary<string, object?>.Empty.Add(PriceColumn, WholePrice).Add("day", "2026-12-26");
        var snapshot = new QueryObservation(1, [row]);
        await using var channel = new LinkSnapshotChannel(snapshot, [new("day", "DATE"), new(PriceColumn, "DECIMAL(10,2)")]);
        await foreach (var statement in channel.ExecuteAsync("items.list", ExecutionOptions.Everything, CancellationToken.None))
        {
            await foreach (var values in statement.Rows!.Rows)
            {
                await Assert.That(values[0]).IsTypeOf<DateOnly>();
                await Assert.That(values[0]).IsEqualTo(ExpectedDay);
                await Assert.That(values[1]).IsTypeOf<decimal>();
                await Assert.That(values[1]).IsEqualTo(DecimalPrice);
            }
        }
    }
}
