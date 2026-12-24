// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bounded consumption of pages with hidden text distinct keys.</summary>
public sealed class SqlIntegerLaneTextPageTests
{
    /// <summary>Source layout with a text key and integral payload.</summary>
    private const string Schema = "k TEXT, payload INTEGER";

    /// <summary>Projected payload column name.</summary>
    private const string Winner = "winner";

    /// <summary>Source size exceeds the requested page.</summary>
    private const int RecordCount = 4099;

    /// <summary>Number of adjacent source records with each key.</summary>
    private const int RepeatsPerKey = 2;

    /// <summary>Pagination stops after finding the requested unique text keys and keeps their first payloads.</summary>
    /// <param name="filtered">Whether a predicate excludes the initial duplicate keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task DistinctOnTextPageDoesNotReadAhead(bool filtered)
    {
        const int pageSize = 2;
        const int unfilteredFirst = 2;
        const int filteredFirst = 6;
        const int unfilteredSecond = 4;
        const int filteredSecond = 8;
        const int unfilteredReads = 5;
        const int filteredReads = 9;
        var layout = new SqlLayout(Schema);
        var state = new SourceState();
        var filter = filtered ? "WHERE payload >= 4" : string.Empty;
        var result = SqlExtensions.Bind(
            Pull(layout, state),
            SqlGrammar.Parse($"SELECT DISTINCT ON (k) payload AS winner FROM t {filter} LIMIT 2 OFFSET 1"),
            layout.Selectors,
            CancellationToken.None,
            scan: (layout, false));
        var rows = await result.Rows.ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(pageSize);
        await Assert.That(rows[0][Winner]).IsEqualTo(filtered ? filteredFirst : unfilteredFirst);
        await Assert.That(rows[1][Winner]).IsEqualTo(filtered ? filteredSecond : unfilteredSecond);
        await Assert.That(state.Pulled).IsEqualTo(filtered ? filteredReads : unfilteredReads);
        await Assert.That(state.Disposed).IsTrue();
    }

    /// <summary>Disposing a partially consumed text-key page closes its source without further reads.</summary>
    /// <param name="filtered">Whether a predicate excludes the initial duplicate keys.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task EarlyDisposalClosesDistinctOnTextSource(bool filtered)
    {
        const int unfilteredFirst = 2;
        const int filteredFirst = 6;
        const int unfilteredReads = 3;
        const int filteredReads = 7;
        var layout = new SqlLayout(Schema);
        var state = new SourceState();
        var filter = filtered ? "WHERE payload >= 4" : string.Empty;
        var result = SqlExtensions.Bind(
            Pull(layout, state),
            SqlGrammar.Parse($"SELECT DISTINCT ON (k) payload AS winner FROM t {filter} LIMIT 1 OFFSET 1"),
            layout.Selectors,
            CancellationToken.None,
            scan: (layout, false));
        await using (var cursor = result.Rows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(cursor.Current[Winner]).IsEqualTo(filtered ? filteredFirst : unfilteredFirst);
            await Assert.That(state.Pulled).IsEqualTo(filtered ? filteredReads : unfilteredReads);
            await Assert.That(state.Disposed).IsFalse();
        }

        await Assert.That(state.Pulled).IsEqualTo(filtered ? filteredReads : unfilteredReads);
        await Assert.That(state.Disposed).IsTrue();
    }

    /// <summary>Produces duplicate text keys with distinct payloads while recording source activity.</summary>
    /// <param name="layout">Source record layout.</param>
    /// <param name="state">Observed source state.</param>
    /// <returns>Source records.</returns>
    private static async IAsyncEnumerable<SqlRecord> Pull(SqlLayout layout, SourceState state)
    {
        await Task.CompletedTask;
        try
        {
            for (var index = 0; index < RecordCount; index++)
            {
                state.Pulled++;
                yield return layout.Build([$"key-{index / RepeatsPerKey}", index], index);
            }
        }
        finally
        {
            state.Disposed = true;
        }
    }

    /// <summary>Tracks source activity independently of the result enumerator.</summary>
    private sealed class SourceState
    {
        /// <summary>Gets or sets the number of records requested.</summary>
        public int Pulled { get; set; }

        /// <summary>Gets or sets a value indicating whether the source was disposed.</summary>
        public bool Disposed { get; set; }
    }
}
