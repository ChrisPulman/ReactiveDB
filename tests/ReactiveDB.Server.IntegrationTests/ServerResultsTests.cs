// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Tests;

/// <summary>Checks real server result-set traversal including empty intermediate sets.</summary>
public sealed class ServerResultsTests
{
    /// <summary>Portable parameterless statements with an empty middle result set.</summary>
    private const string Sql = "SELECT 10 AS value; SELECT 20 AS value WHERE 1 = 0; SELECT 30 AS value";

    /// <summary>First returned numeric value.</summary>
    private const long First = 10;

    /// <summary>Final returned numeric value.</summary>
    private const long Last = 30;

    /// <summary>Index of the last result set including the empty middle set.</summary>
    private const int LastSet = 2;

    /// <summary>Counts the empty set in dictionary result metadata and keeps both visible rows.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task DictionaryResultsIncludeEmptySetInIndexes()
    {
        var fixture = await ServerFixture.OpenAsync();
        var rows = await fixture.Database.QueryMultipleAsync(
            static command => command.CommandText = Sql,
            null,
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(LastSet);
        await Assert.That(rows[0].ResultIndex).IsEqualTo(0);
        await Assert.That(rows[1].ResultIndex).IsEqualTo(LastSet);
        await Assert.That(rows[0].RowIndex).IsEqualTo(0L);
        await Assert.That(rows[1].RowIndex).IsEqualTo(0L);
        await Assert.That(Convert.ToInt64(rows[0].Value["value"], CultureInfo.InvariantCulture)).IsEqualTo(First);
        await Assert.That(Convert.ToInt64(rows[1].Value["value"], CultureInfo.InvariantCulture)).IsEqualTo(Last);
    }

    /// <summary>Passes physical result indexes to the typed projector and restarts row indexes.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task TypedResultsPreserveSetIndexes()
    {
        var fixture = await ServerFixture.OpenAsync();
        var rows = await fixture.Database.QueryMultipleAsync(
            static command => command.CommandText = Sql,
            null,
            static (resultIndex, record) => (Set: resultIndex, Number: Convert.ToInt64(record.GetValue(0), CultureInfo.InvariantCulture)),
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(LastSet);
        await Assert.That(rows[0].Value).IsEqualTo((0, First));
        await Assert.That(rows[1].Value).IsEqualTo((LastSet, Last));
        await Assert.That(rows[1].ResultIndex).IsEqualTo(LastSet);
        await Assert.That(rows[1].RowIndex).IsEqualTo(0L);
    }
}
