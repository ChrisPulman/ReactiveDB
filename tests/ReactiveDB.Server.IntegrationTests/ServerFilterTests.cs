// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks generated, parameterized filters against the live server fixture.</summary>
public sealed class ServerFilterTests
{
    /// <summary>Read-only fixture table.</summary>
    private const string Table = "rx_events";

    /// <summary>Key column.</summary>
    private const string Id = "id";

    /// <summary>Device column.</summary>
    private const string Device = "device";

    /// <summary>Nullable measurement column.</summary>
    private const string Reading = "reading";

    /// <summary>Seeded value that resembles a SQL injection.</summary>
    private const string Hostile = "sensor' OR 1=1 --";

    /// <summary>Absent value that also resembles a SQL injection.</summary>
    private const string MissingHostile = "missing' OR 1=1 --";

    /// <summary>Identifier of the row with a null reading.</summary>
    private const int NullId = 2;

    /// <summary>Identifier of the third row.</summary>
    private const int ThirdId = 3;

    /// <summary>Identifier of the fourth row.</summary>
    private const int FourthId = 4;

    /// <summary>Identifier of the hostile-value row.</summary>
    private const int FifthId = 5;

    /// <summary>Measurement used by the combined-filter test.</summary>
    private const int MinimumReading = 30;

    /// <summary>Equality and inequality handle CLR null and database null consistently.</summary>
    /// <param name="comparison">Null comparison.</param>
    /// <param name="databaseNull">Whether the filter uses <see cref="DBNull.Value"/>.</param>
    /// <param name="typed">Whether to use the typed scan overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(RelationalComparison.Equal, false, false)]
    [Arguments(RelationalComparison.Equal, true, false)]
    [Arguments(RelationalComparison.NotEqual, false, false)]
    [Arguments(RelationalComparison.NotEqual, true, false)]
    [Arguments(RelationalComparison.Equal, false, true)]
    [Arguments(RelationalComparison.Equal, true, true)]
    [Arguments(RelationalComparison.NotEqual, false, true)]
    [Arguments(RelationalComparison.NotEqual, true, true)]
    public async Task NullEqualityAndInequality(RelationalComparison comparison, bool databaseNull, bool typed)
    {
        var fixture = await ServerFixture.OpenAsync();
        object? value = databaseNull ? DBNull.Value : null;
        var options = Options([new(Reading, comparison, value)]);
        var actual = await ScanIdsAsync(fixture, options, typed);
        int[] expected = comparison == RelationalComparison.Equal ? [NullId] : [1, ThirdId, FourthId, FifthId];
        await Assert.That(actual).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Injection-shaped values match only literal stored text.</summary>
    /// <param name="value">Filter value.</param>
    /// <param name="matches">Whether the fixture contains that exact value.</param>
    /// <param name="typed">Whether to use the typed scan overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(Hostile, true, false)]
    [Arguments(MissingHostile, false, false)]
    [Arguments(Hostile, true, true)]
    [Arguments(MissingHostile, false, true)]
    public async Task InjectionShapedValuesRemainLiteral(string value, bool matches, bool typed)
    {
        var fixture = await ServerFixture.OpenAsync();
        var actual = await ScanIdsAsync(fixture, Options([new(Device, RelationalComparison.Equal, value)]), typed);
        int[] expected = matches ? [FifthId] : [];
        await Assert.That(actual).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Combines multiple independently bound filters using logical AND.</summary>
    /// <param name="typed">Whether to use the typed scan overload.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task MultipleFiltersAreConjunctive(bool typed)
    {
        var fixture = await ServerFixture.OpenAsync();
        var options = Options(
            new(Device, RelationalComparison.Equal, "alpha"),
            new(Reading, RelationalComparison.GreaterThanOrEqual, MinimumReading),
            new(Reading, RelationalComparison.NotEqual, null),
            new(Id, RelationalComparison.LessThan, FifthId));
        var actual = await ScanIdsAsync(fixture, options, typed);
        int[] expected = [FourthId];
        await Assert.That(actual).IsEquivalentTo(expected, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Builds a deterministic key-only filtered scan.</summary>
    /// <param name="filters">Conjunctive filters.</param>
    /// <returns>Scan request.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static RelationalScan Options(params RelationalFilter[] filters) => new() { Columns = [Id], Filters = filters, OrderBy = [new(Id, false)] };

    /// <summary>Reads integer keys using either supported projection overload.</summary>
    /// <param name="fixture">Live server fixture.</param>
    /// <param name="options">Scan request.</param>
    /// <param name="typed">Whether to use typed projection.</param>
    /// <returns>Keys in scan order.</returns>
    private static async Task<int[]> ScanIdsAsync(ServerFixture fixture, RelationalScan options, bool typed)
    {
        if (typed)
        {
            return await fixture.ScanAsync(Table, options, static record => Convert.ToInt32(record.GetValue(0), CultureInfo.InvariantCulture), CancellationToken.None).ToArrayAsync();
        }

        var rows = await fixture.ScanAsync(Table, options, CancellationToken.None).ToArrayAsync();
        var ids = new int[rows.Length];
        for (var index = 0; index < rows.Length; index++)
        {
            ids[index] = Convert.ToInt32(rows[index][Id], CultureInfo.InvariantCulture);
        }

        return ids;
    }
}
