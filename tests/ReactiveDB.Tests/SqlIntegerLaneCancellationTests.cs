// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation and source disposal for streaming integer distinct queries.</summary>
public sealed class SqlIntegerLaneCancellationTests
{
    /// <summary>Direct integer columns eligible for the integer lane.</summary>
    private const string Schema = "a INTEGER, b BIGINT";

    /// <summary>Input length extending beyond several scan batches.</summary>
    private const int RecordCount = 8_193;

    /// <summary>Cancellation point after two batches containing only duplicates.</summary>
    private const int CancelAt = 4_099;

    /// <summary>The repeated integer value.</summary>
    private const int IntegerValue = 7;

    /// <summary>The repeated long value exceeds the integer range.</summary>
    private const long LongValue = 4_294_967_296;

    /// <summary>Cancellation interrupts duplicate-only input even when no new result is emitted.</summary>
    /// <param name="sql">An unordered direct integer distinct projection.</param>
    /// <param name="producer">Whether cancellation uses the statement token.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("SELECT DISTINCT a FROM t", false)]
    [Arguments("SELECT DISTINCT a FROM t", true)]
    [Arguments("SELECT DISTINCT b FROM t", false)]
    [Arguments("SELECT DISTINCT b FROM t", true)]
    [Arguments("SELECT DISTINCT a, b FROM t", false)]
    [Arguments("SELECT DISTINCT a, b FROM t", true)]
    public async Task DuplicateOnlyRunObservesCancellation(string sql, bool producer)
    {
        var layout = new SqlLayout(Schema);
        var state = new SourceState();
        using var query = new CancellationTokenSource();
        using var enumeration = new CancellationTokenSource();
        var result = SqlExtensions.Bind(Pull(layout, state, producer ? query : enumeration), SqlGrammar.Parse(sql), layout.Selectors, query.Token, scan: (layout, false));
        await using (var cursor = result.Rows.GetAsyncEnumerator(enumeration.Token))
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
            await Assert.That(state.Pulled).IsEqualTo(CancelAt);
        }

        await Assert.That(state.Disposed).IsTrue();
    }

    /// <summary>Breaking after the first distinct result disposes input without draining duplicates.</summary>
    /// <param name="sql">An unordered direct integer distinct projection.</param>
    /// <returns>The test completion task.</returns>
    [Test]
    [Arguments("SELECT DISTINCT a FROM t")]
    [Arguments("SELECT DISTINCT b FROM t")]
    [Arguments("SELECT DISTINCT a, b FROM t")]
    public async Task EarlyBreakDisposesSource(string sql)
    {
        var layout = new SqlLayout(Schema);
        var state = new SourceState();
        var result = SqlExtensions.Bind(Pull(layout, state), SqlGrammar.Parse(sql), layout.Selectors, CancellationToken.None, scan: (layout, false));
        await using (var cursor = result.Rows.GetAsyncEnumerator())
        {
            await Assert.That(await cursor.MoveNextAsync()).IsTrue();
        }

        await Assert.That(state.Pulled).IsLessThan(RecordCount);
        await Assert.That(state.Disposed).IsTrue();
    }

    /// <summary>Supplies duplicates without independently observing cancellation.</summary>
    /// <param name="layout">The direct table layout.</param>
    /// <param name="state">Source progress and lifetime observations.</param>
    /// <param name="cancellation">The optional token source canceled during duplicate input.</param>
    /// <returns>The duplicate records.</returns>
    private static async IAsyncEnumerable<SqlRecord> Pull(SqlLayout layout, SourceState state, CancellationTokenSource? cancellation = null)
    {
        await Task.CompletedTask;
        try
        {
            for (var index = 0; index < RecordCount; index++)
            {
                state.Pulled++;
                if (state.Pulled == CancelAt && cancellation is not null)
                {
                    await cancellation.CancelAsync();
                }

                yield return layout.Build([IntegerValue, LongValue], index);
            }
        }
        finally
        {
            state.Disposed = true;
        }
    }

    /// <summary>Records source consumption and disposal independently of cancellation.</summary>
    private sealed class SourceState
    {
        /// <summary>Gets or sets the number of source records requested.</summary>
        public int Pulled { get; set; }

        /// <summary>Gets or sets a value indicating whether the source has been disposed.</summary>
        public bool Disposed { get; set; }
    }
}
