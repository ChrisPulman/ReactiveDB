// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.State.Code;

namespace ReactiveDB.UI.State;

/// <summary>Describes executions in the status line.</summary>
internal static class RunText
{
    /// <summary>Describes a running script.</summary>
    /// <param name="run">Execution.</param>
    /// <param name="part">What is running, for example "line 3", or null for a whole script.</param>
    /// <returns>Status text.</returns>
    internal static string Progress(QueryRun run, string? part = null) =>
        $"{(run.IsCanceling ? "Canceling" : "Running")}{(part is null ? string.Empty : $" {part}")}… {StatusText.Rows(run.Rows?.Count ?? 0)}, {StatusText.Duration(run.Elapsed)}";

    /// <summary>Describes a finished script.</summary>
    /// <param name="run">Execution.</param>
    /// <param name="inTransaction">Whether a transaction is still open.</param>
    /// <param name="syntax">Language of the script, or null when every statement has its own outcome.</param>
    /// <returns>Status text.</returns>
    internal static string Outcome(QueryRun run, bool inTransaction = false, CodeSyntax? syntax = null)
    {
        var time = StatusText.Duration(run.Elapsed);
        return run.Phase.Value switch
        {
            RunPhase.Failed when run.Failure is UncertainCommandException => $"Not confirmed after {time}. The command may have been executed.",
            RunPhase.Failed => $"Failed after {time}{Undone(run, inTransaction)}",
            RunPhase.Canceled when run.Failure is UnansweredRequestException => $"Canceled after {time}. The server may still finish the request.",
            RunPhase.Canceled when run.Rows is { } rows => $"Canceled after {time}, {StatusText.Rows(rows.Count)} received{Undone(run, inTransaction)}",
            RunPhase.Canceled => $"Canceled after {time}{Undone(run, inTransaction)}",
            _ => Completed(run, syntax),
        };
    }

    /// <summary>Tells what happened to the changes of a script that stopped inside its own transaction.</summary>
    /// <param name="run">Execution.</param>
    /// <param name="inTransaction">Whether a transaction is still open.</param>
    /// <returns>Text to append, which is empty when no transaction was undone.</returns>
    private static string Undone(QueryRun run, bool inTransaction)
    {
        var began = false;
        foreach (var outcome in run.Outcomes)
        {
            var route = NativeStatement.Route(outcome.Sql);
            began = route is NativeRoute.Begin || (began && route is not (NativeRoute.Commit or NativeRoute.Rollback));
        }

        return began && !inTransaction ? ". The changes of its transaction were undone." : string.Empty;
    }

    /// <summary>Describes a script that ended normally.</summary>
    /// <param name="run">Execution.</param>
    /// <param name="syntax">Language of the script, or null when every statement has its own outcome.</param>
    /// <returns>Status text.</returns>
    private static string Completed(QueryRun run, CodeSyntax? syntax)
    {
        if (run.Outcomes is not [var single])
        {
            return run.Outcomes.Count == 0
                ? $"Done in {StatusText.Duration(run.Elapsed)}"
                : $"{StatusText.Count(Statements(run, syntax), "statement")} in {StatusText.Duration(run.Elapsed)}{Changed(run)}{Storage(run)}";
        }

        if (single.Rows is not { } rows)
        {
            return $"{single.Work} in {StatusText.Duration(run.Elapsed)}";
        }

        if (rows.Problem is not null)
        {
            return single.Message!;
        }

        var text = $"{StatusText.Rows(rows.Count, run.Elapsed)}{Storage(run)}";
        return single.Truncated ? $"First {text}. More are available: raise the limit or export." : text;
    }

    /// <summary>Counts the statements of a script. A server that receives several at once does not report each of them.</summary>
    /// <param name="run">Execution.</param>
    /// <param name="syntax">Language of the script, or null when every statement has its own outcome.</param>
    /// <returns>Number of statements.</returns>
    private static int Statements(QueryRun run, CodeSyntax? syntax)
    {
        var outcomes = run.Outcomes;
        for (var index = 1; syntax is not null && index < outcomes.Count; index++)
        {
            if (ReferenceEquals(outcomes[index].Sql, outcomes[index - 1].Sql))
            {
                return CodeStatements.Split(syntax, run.Sql).Count;
            }
        }

        return outcomes.Count;
    }

    /// <summary>Counts the rows that a script changed.</summary>
    /// <param name="run">Execution.</param>
    /// <returns>Text to append, which is empty when nothing was changed.</returns>
    private static string Changed(QueryRun run) => run.Affected == 0 ? string.Empty : $", {StatusText.Rows(run.Affected)} changed";

    /// <summary>Describes the space used by large results.</summary>
    /// <param name="run">Execution.</param>
    /// <returns>Text to append, which is empty while everything fits in memory.</returns>
    private static string Storage(QueryRun run) =>
        run.FileBytes == 0 ? string.Empty : $", {StatusText.Size(run.MemoryBytes)} in memory and {StatusText.Size(run.FileBytes)} on disk";
}
