// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Code;
using ReactiveDB.UI.Tests.Data;

namespace ReactiveDB.UI.Tests.State;

/// <summary>Checks executions with several outcomes, limits, cancellation and storage.</summary>
public sealed class QueryRunTests
{
    /// <summary>Rows kept from each result.</summary>
    private const int Limit = 2;

    /// <summary>Rows changed by a command.</summary>
    private const int Changed = 5;

    /// <summary>Memory that holds only a few rows.</summary>
    private const int SmallMemory = 1 << 10;

    /// <summary>Script text.</summary>
    private const string Script = "run";

    /// <summary>Values of a result that is longer than the limit.</summary>
    private const string Three = "1;2;3";

    /// <summary>Failure of a source.</summary>
    private const string Broken = "Broken.";

    /// <summary>Start of the description of an incomplete result.</summary>
    private const string Stopped = "Stopped after ";

    /// <summary>Column of the prepared rows.</summary>
    private const string Column = "id";

    /// <summary>A script publishes each outcome with its rows, count, message and duration.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PublishesEveryOutcome()
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        await using var channel = new ScriptChannel(static _ =>
        [
            new("INSERT", null, Changed, "Stored."),
            new("SELECT 1", SessionReader.Rows(Column, Three), 0),
            new("SELECT 2", SessionReader.Rows(Column, "1;2"), 0),
        ]);
        await using var run = new QueryRun(channel, Script, new(Limit));
        await run.Completion;
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Completed);
        await Assert.That(string.Join(';', channel.Limits)).IsEqualTo("3");
        var outcomes = run.Outcomes;
        await Assert.That(string.Join(';', Array.ConvertAll([.. outcomes], static outcome => $"{outcome.Sql}|{outcome.Rows?.Count}|{outcome.Affected}|{outcome.Truncated}|{outcome.Message}")))
            .IsEqualTo("INSERT||5|False|Stored.;SELECT 1|2|0|True|;SELECT 2|2|0|False|");
        await Assert.That(run.CompleteRows()).IsSameReferenceAs(outcomes[^1].Rows);
        await Assert.That(Array.TrueForAll([.. outcomes], static outcome => outcome.Duration is not null)).IsTrue();
        await Assert.That(run.Affected).IsEqualTo(Changed);
        await Assert.That(ReferenceEquals(run.Rows, outcomes[^1].Rows)).IsTrue();
        await Assert.That(RunText.Outcome(run)).StartsWith("3 statements in ");
    }

    /// <summary>A text that the server sends after the last row belongs to its statement. It is not a statement of its own.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateTextsBelongToTheirStatement()
    {
        await using var channel = new ScriptChannel(static sql =>
        [
            new(sql, SessionReader.Rows(Column, "1"), 0, "First."),
            new(sql, null, 0, "Second.") { IsNote = true },
        ]);
        await using var run = new QueryRun(channel, Script, new(Limit));
        await run.Completion;
        await Assert.That(run.Outcomes).HasSingleItem();
        await Assert.That(run.Outcomes[0].Message).IsEqualTo($"First.{Environment.NewLine}Second.");
        await Assert.That(RunText.Outcome(run)).StartsWith("1 row in ");
    }

    /// <summary>A server that receives a whole script reports fewer outcomes than statements, and the text still counts what the user wrote.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CountsWrittenStatements()
    {
        const string script = "CREATE TABLE a (n INT); INSERT INTO a VALUES (1); SELECT n FROM a; SELECT 'a;b'";
        await using var channel = new ScriptChannel(static sql => [new(sql, SessionReader.Rows(Column, "1"), 0), new(sql, SessionReader.Rows(Column, "2"), 1)]);
        await using var run = new QueryRun(channel, script, new(Limit));
        await run.Completion;
        await Assert.That(RunText.Outcome(run, false, CodeSyntax.MySql)).StartsWith("4 statements in ");
    }

    /// <summary>One result is described with its rows, and a limited one says that there are more.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesOneResult()
    {
        await using var channel = new ScriptChannel(static sql => [new(sql, SessionReader.Rows(Column, sql), 0)]);
        await using var one = new QueryRun(channel, "1", new(Limit));
        await one.Completion;
        await Assert.That(RunText.Outcome(one)).StartsWith("1 row in ");
        await using var limited = new QueryRun(channel, Three, new(Limit));
        await limited.Completion;
        await Assert.That(RunText.Outcome(limited)).StartsWith("First 2 rows in ");
        await using var complete = new QueryRun(channel, Three, new());
        await complete.Completion;
        await Assert.That(RunText.Outcome(complete)).StartsWith("3 rows in ");
        await Assert.That(channel.Limits[^1]).IsEqualTo(0);
    }

    /// <summary>A failure keeps the outcomes before it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsOutcomesBeforeFailure()
    {
        await using var channel = new ScriptChannel(static sql => [new(sql, SessionReader.Rows(Column, "1"), 0)]) { Failure = new InvalidOperationException(Broken) };
        await using var run = new QueryRun(channel, Script, new(Limit));
        await run.Completion;
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Failed);
        await Assert.That(run.Error).IsEqualTo(Broken);
        await Assert.That(run.Rows!.Count).IsEqualTo(1);
        await Assert.That(RunText.Outcome(run)).StartsWith("Failed after ");
    }

    /// <summary>A statement that fails after some rows does not look complete, and one that fails before them has no result.</summary>
    /// <param name="rows">Rows before the failure.</param>
    /// <param name="expected">Expected end of the description, or null when nothing is described.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, null)]
    [Arguments(1, ", 1 row received")]
    public async Task DescribesPartialResult(int rows, string? expected)
    {
        await using var channel = new ScriptChannel(sql => [new(sql, new(Names(), BrokenAsync(rows)), 0)]);
        await using var run = new QueryRun(channel, Script, new());
        await run.Completion;
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Failed);
        await Assert.That(run.Outcomes.Count).IsEqualTo(rows);
        if (expected is null)
        {
            return;
        }

        await Assert.That(run.Outcomes[0].Summary).StartsWith(Stopped);
        await Assert.That(run.Outcomes[0].Summary).EndsWith(expected);
    }

    /// <summary>Canceling stops an endless result, keeps its rows and releases them with the run.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancelsEndlessResult()
    {
        await using var channel = new ScriptChannel(static sql => [new(sql, new(Names(), EndlessAsync()), 0)]);
        var run = new QueryRun(channel, Script, new());
        await Assert.That(RunText.Progress(run)).StartsWith("Running… ");
        while (run.Rows is not { Count: > Limit })
        {
            await Task.Yield();
        }

        run.Cancel();
        await run.Completion;
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Canceled);
        var rows = run.Rows!;
        await Assert.That(run.Outcomes[0].Summary).StartsWith(Stopped);
        await Assert.That(rows.Row(1)![0]).IsEqualTo(1L);
        await Assert.That(RunText.Outcome(run)).EndsWith(" received");
        await run.DisposeAsync();
        await Assert.That(rows.Row(0)).IsNull();
    }

    /// <summary>The rows before a failure or a cancellation are not taken for the whole result.</summary>
    /// <param name="fails">Whether the source fails instead of being stopped.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task StoppedResultIsNotComplete(bool fails)
    {
        await using var channel = new ScriptChannel(sql => [new(sql, new(Names(), fails ? BrokenAsync(1) : EndlessAsync()), 0)]);
        await using var run = new QueryRun(channel, Script, new());
        while (!fails && run.Rows is not { Count: > 0 })
        {
            await Task.Yield();
        }

        if (!fails)
        {
            run.Cancel();
        }

        await run.Completion;
        await Assert.That(run.Phase.Value).IsEqualTo(fails ? RunPhase.Failed : RunPhase.Canceled);
        await Assert.That(run.CompleteRows).Throws<InputException>().WithMessageContaining("the result is not complete");
    }

    /// <summary>A cancellation that comes after the last answer has stopped nothing, so the description tells what the script did.</summary>
    /// <param name="hasRows">Whether the script returns rows instead of changing some.</param>
    /// <param name="expected">Start of the description.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, "5 rows changed in ")]
    [Arguments(true, "3 rows in ")]
    public async Task LateCancellationStopsNothing(bool hasRows, string expected)
    {
        var answered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var channel = new ScriptChannel(sql => [hasRows ? new(sql, SessionReader.Rows(Column, Three), 0) : new(sql, null, Changed)]);
        await using var run = new QueryRun(
            channel,
            Script,
            new(),
            track: async (receive, token) =>
            {
                await receive(token);
                answered.SetResult();
                await release.Task;
            });
        await answered.Task.WaitAsync(TestHangGuard.Duration);
        run.Cancel();
        release.SetResult();
        await run.Completion;
        await Assert.That(run.IsCanceling).IsTrue();
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Completed);
        await Assert.That(run.Outcomes[0].IsStopped).IsFalse();
        await Assert.That(RunText.Outcome(run)).StartsWith(expected);
    }

    /// <summary>A result that fills the disk limit keeps the received rows and says why it stopped.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsFullStorage()
    {
        using var directory = new TemporaryDirectory();
        await using var channel = new ScriptChannel(static sql => [new(sql, new(Names(), EndlessAsync()), 0)]);
        await using var run = new QueryRun(channel, Script, new(), new(directory.File("results"), SmallMemory, SmallMemory));
        await run.Completion;
        await Assert.That(run.Phase.Value).IsEqualTo(RunPhase.Completed);
        var outcome = run.Outcomes[0];
        await Assert.That(outcome.Truncated).IsTrue();
        await Assert.That(outcome.Rows!.Count).IsGreaterThan(Limit);
        await Assert.That(run.CompleteRows).Throws<InputException>().WithMessageContaining("temporary storage is full");
        await Assert.That(RunText.Outcome(run)).StartsWith("Showing the first ");
    }

    /// <summary>A long script lists a limited number of commands and results, and counts the others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LimitsOutcomes()
    {
        await using var commands = new ScriptChannel(static sql => Enumerable.Repeat(new StatementResult(sql, null, 1), QueryRun.MaximumOutcomes + Changed));
        await using var writes = new QueryRun(commands, Script, new());
        await writes.Completion;
        await Assert.That(writes.Outcomes.Count).IsEqualTo(QueryRun.MaximumOutcomes);
        await Assert.That(writes.Outcomes[^1].Affected).IsEqualTo(Changed + 1);
        await Assert.That(writes.Affected).IsEqualTo(QueryRun.MaximumOutcomes + Changed);

        await using var results = new ScriptChannel(static sql =>
            Array.ConvertAll(new int[QueryRun.MaximumResults + 1], _ => new StatementResult(sql, SessionReader.Rows(Column, "1"), 0)));
        await using var reads = new QueryRun(results, Script, new());
        await reads.Completion;
        await Assert.That(reads.Outcomes[^1].Rows).IsNull();
        await Assert.That(reads.Outcomes[^1].Message).StartsWith("This result is not shown");
    }

    /// <summary>Creates the names of an endless result.</summary>
    /// <returns>One name.</returns>
    private static ColumnNames Names()
    {
        var names = new ColumnNames();
        names.Set([Column]);
        return names;
    }

    /// <summary>Returns some rows and fails.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>Rows with one number.</returns>
    /// <exception cref="InvalidOperationException">Always.</exception>
    private static async IAsyncEnumerable<object?[]> BrokenAsync(int count)
    {
        await Task.Yield();
        for (var index = 0L; index < count; index++)
        {
            yield return [index];
        }

        throw new InvalidOperationException(Broken);
    }

    /// <summary>Counts until it is stopped.</summary>
    /// <param name="cancellationToken">Stops counting.</param>
    /// <returns>Rows with one number.</returns>
    private static async IAsyncEnumerable<object?[]> EndlessAsync([EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await Task.Yield();
        for (var index = 0L; !cancellationToken.IsCancellationRequested; index++)
        {
            yield return [index];
        }
    }
}
