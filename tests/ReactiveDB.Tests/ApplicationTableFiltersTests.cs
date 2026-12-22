// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative advisory filter extraction for application table scans.</summary>
public sealed class ApplicationTableFiltersTests
{
    /// <summary>Ordinal of the string field.</summary>
    private const int TextColumn = 1;

    /// <summary>Ordinal of the long integer field.</summary>
    private const int LongColumn = 2;

    /// <summary>Number of extracted conjuncts in the paired examples.</summary>
    private const int PairCount = 2;

    /// <summary>Integer comparison fixture value.</summary>
    private const int NegativeValue = -7;

    /// <summary>Integer lower bound in the string conjunction.</summary>
    private const int LowerBound = 2;

    /// <summary>Integer equality value in the partial conjunction.</summary>
    private const int IdValue = 3;

    /// <summary>Columns available to the scan.</summary>
    private static readonly ApplicationTableColumn[] Columns =
    [
        new("id", typeof(int)),
        new("label", typeof(string)),
        new("wide", typeof(long)),
        new("fraction", typeof(double))
    ];

    /// <summary>Extracts each supported integer comparison with its schema ordinal and type.</summary>
    /// <param name="operation">Comparison operator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("=")]
    [Arguments("<>")]
    [Arguments("!=")]
    [Arguments("<")]
    [Arguments("<=")]
    [Arguments(">")]
    [Arguments(">=")]
    public async Task IntegerComparison(string operation)
    {
        var filters = SqlApplicationFilters.Parse($"ID {operation} -7", Columns);
        await Assert.That(filters.Length).IsEqualTo(1);
        await Assert.That(filters[0].Column).IsEqualTo(0);
        await Assert.That(filters[0].Operator).IsEqualTo(operation);
        await Assert.That(filters[0].Value).IsEqualTo(NegativeValue);
    }

    /// <summary>Decodes quoted strings and ignores logical keywords inside literals.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StringLiteralAndConjunction()
    {
        const string text = "rock 'n' roll OR jazz AND blues";
        var filters = SqlApplicationFilters.Parse("label = 'rock ''n'' roll OR jazz AND blues' AND id >= 2", Columns);
        await Assert.That(filters.Length).IsEqualTo(PairCount);
        await Assert.That(filters[0].Column).IsEqualTo(TextColumn);
        await Assert.That(filters[0].Operator).IsEqualTo("=");
        await Assert.That(filters[0].Value).IsEqualTo(text);
        await Assert.That(filters[1].Column).IsEqualTo(0);
        await Assert.That(filters[1].Operator).IsEqualTo(">=");
        await Assert.That(filters[1].Value).IsEqualTo(LowerBound);
    }

    /// <summary>Pushes only safe comparisons preceding the first residual expression.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialConjunction()
    {
        var filters = SqlApplicationFilters.Parse("id = 3 AND label LIKE 'b%' AND wide < 9", Columns);
        await Assert.That(filters.Length).IsEqualTo(1);
        await Assert.That(filters[0].Column).IsEqualTo(0);
        await Assert.That(filters[0].Value).IsEqualTo(IdValue);
    }

    /// <summary>Retains representable integer boundaries and ignores overflow or type mismatches.</summary>
    /// <param name="filter">Predicate to parse.</param>
    /// <param name="column">Expected ordinal, or -1 for no filter.</param>
    /// <param name="value">Expected boxed value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id = -2147483648", 0, int.MinValue)]
    [Arguments("id = 2147483647", 0, int.MaxValue)]
    [Arguments("wide = -9223372036854775808", LongColumn, long.MinValue)]
    [Arguments("wide = 9223372036854775807", LongColumn, long.MaxValue)]
    [Arguments("id = 2147483648", -1, null)]
    [Arguments("wide = 9223372036854775808", -1, null)]
    [Arguments("id = '1'", -1, null)]
    [Arguments("label = 1", -1, null)]
    [Arguments("fraction = 1", -1, null)]
    [Arguments("missing = 1", -1, null)]
    public async Task BoundariesAndTypes(string filter, int column, object? value)
    {
        var filters = SqlApplicationFilters.Parse(filter, Columns);
        if (column < 0)
        {
            await Assert.That(filters.Length).IsEqualTo(0);
            return;
        }

        await Assert.That(filters.Length).IsEqualTo(1);
        await Assert.That(filters[0].Column).IsEqualTo(column);
        await Assert.That(filters[0].Value).IsEqualTo(value);
    }

    /// <summary>Fails closed for ambiguous, disjunctive or malformed expressions.</summary>
    /// <param name="filter">Unsafe or malformed predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("app_fail(id) = 1 AND id >= 2")]
    [Arguments("id=1OR id=2 AND id=3")]
    [Arguments("id = 1 OR id = 2")]
    [Arguments("id BETWEEN 1 AND 3")]
    [Arguments("id = 1 AND label = 'unterminated")]
    [Arguments("id = 1 -- comment")]
    [Arguments("id = 1 /* comment */")]
    [Arguments("id = 1 AND (wide = 2")]
    [Arguments("id =")]
    public async Task UnsafeExpressionsAreNotPushed(string filter)
    {
        var filters = SqlApplicationFilters.Parse(filter, Columns);
        await Assert.That(filters.Length).IsEqualTo(0);
    }
}
